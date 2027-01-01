using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.Modules.Platform.Backups;

/// <summary>
/// Bound from "GoogleDrive" (user-secrets in Development, environment variables on a server): an OAuth client of the
/// owner's own Google Cloud project. Empty = the "Connect Google Drive" button explains how to set it up.
/// </summary>
public sealed class GoogleDriveOptions
{
    public const string SectionName = "GoogleDrive";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    /// <summary>Optional. Default: this site's /api/auth/google-drive/callback as the browser reached it.</summary>
    public string? RedirectUri { get; set; }
}

public sealed class GoogleDriveException(string message) : Exception(message);

/// <summary>
/// The few Google Drive calls a backup needs, over plain HTTP (no SDK). Scope drive.file: the app sees only the files
/// it created, never the rest of the owner's Drive.
/// </summary>
public sealed class GoogleDrive(HttpClient http, IOptions<GoogleDriveOptions> options)
{
    public const string Scope = "https://www.googleapis.com/auth/drive.file";
    public const string FolderName = "EAS Backups";
    /// <summary>Upload chunk: a multiple of 256 KB, as Google requires.</summary>
    public const int ChunkBytes = 8 * 1024 * 1024;

    private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";
    private const string Api = "https://www.googleapis.com/drive/v3";
    private const string UploadApi = "https://www.googleapis.com/upload/drive/v3/files";
    private const string FolderMime = "application/vnd.google-apps.folder";

    private GoogleDriveOptions O => options.Value;
    public bool Configured => O.ClientId.Length > 0 && O.ClientSecret.Length > 0;

    public string AuthUrl(string redirectUri, string state) =>
        AuthEndpoint + "?" + Query(new()
        {
            ["client_id"] = O.ClientId, ["redirect_uri"] = redirectUri, ["response_type"] = "code", ["scope"] = Scope,
            ["access_type"] = "offline", ["prompt"] = "consent", ["include_granted_scopes"] = "true", ["state"] = state,
        });

    /// <summary>The sign-in code → a refresh token (kept) and an access token (used now).</summary>
    public async Task<(string Refresh, string Access)> ExchangeAsync(string code, string redirectUri, CancellationToken ct)
    {
        var json = await TokenAsync(new()
        {
            ["code"] = code, ["client_id"] = O.ClientId, ["client_secret"] = O.ClientSecret, ["redirect_uri"] = redirectUri,
            ["grant_type"] = "authorization_code",
        }, ct);
        var refresh = json.TryGetProperty("refresh_token", out var r) ? r.GetString() : null;
        if (string.IsNullOrEmpty(refresh)) throw new GoogleDriveException("Google did not give offline access. Try Connect again.");
        return (refresh, json.GetProperty("access_token").GetString()!);
    }

    public async Task<string> AccessTokenAsync(string refresh, CancellationToken ct)
    {
        var json = await TokenAsync(new()
        {
            ["refresh_token"] = refresh, ["client_id"] = O.ClientId, ["client_secret"] = O.ClientSecret, ["grant_type"] = "refresh_token",
        }, ct);
        return json.GetProperty("access_token").GetString()!;
    }

    public async Task<string> EmailAsync(string access, CancellationToken ct)
    {
        var json = await SendAsync(HttpMethod.Get, $"{Api}/about?fields=user(emailAddress)", access, null, ct);
        return json.GetProperty("user").GetProperty("emailAddress").GetString() ?? "";
    }

    /// <summary>The "EAS Backups" folder: the saved one while it still exists (not trashed), else a new one.</summary>
    public async Task<string> EnsureFolderAsync(string access, string? folderId, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(folderId))
        {
            using var check = await RequestAsync(HttpMethod.Get, $"{Api}/files/{Uri.EscapeDataString(folderId)}?fields=id,trashed", access, null, ct);
            if (check.IsSuccessStatusCode)
            {
                var found = await check.Content.ReadFromJsonAsync<JsonElement>(ct);
                if (!found.GetProperty("trashed").GetBoolean()) return folderId;
            }
            else if (check.StatusCode != HttpStatusCode.NotFound) throw await FailureAsync(check, ct);
        }
        var created = await SendAsync(HttpMethod.Post, $"{Api}/files?fields=id", access,
            JsonContent.Create(new { name = FolderName, mimeType = FolderMime }), ct);
        return created.GetProperty("id").GetString()!;
    }

    /// <summary>Resumable upload in 8 MB chunks; <paramref name="progress"/> gets the bytes sent so far. Returns the file id.</summary>
    public async Task<string> UploadAsync(string access, string folderId, string path, Action<long> progress, CancellationToken ct)
    {
        await using var file = File.OpenRead(path);
        using var start = await RequestAsync(HttpMethod.Post, $"{UploadApi}?uploadType=resumable&fields=id", access,
            JsonContent.Create(new { name = Path.GetFileName(path), parents = new[] { folderId } }), ct,
            r => { r.Headers.Add("X-Upload-Content-Type", "application/zip"); r.Headers.Add("X-Upload-Content-Length", file.Length.ToString()); });
        if (!start.IsSuccessStatusCode) throw await FailureAsync(start, ct);
        var session = start.Headers.Location ?? throw new GoogleDriveException("Google Drive did not start the upload.");

        var buffer = new byte[ChunkBytes];
        long sent = 0;
        while (true)
        {
            var read = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
            using var put = new HttpRequestMessage(HttpMethod.Put, session) { Content = new ByteArrayContent(buffer, 0, read) };
            put.Content.Headers.ContentRange = read == 0
                ? new ContentRangeHeaderValue(file.Length)                                  // an empty file: "bytes */0"
                : new ContentRangeHeaderValue(sent, sent + read - 1, file.Length);
            using var reply = await http.SendAsync(put, ct);
            sent += read;
            progress(sent);
            if (reply.StatusCode == (HttpStatusCode)308) continue;                           // "resume incomplete": send the next chunk
            if (!reply.IsSuccessStatusCode) throw await FailureAsync(reply, ct);
            return (await reply.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetString()!;
        }
    }

    /// <summary>Deletes for good (no Drive trash). A file already gone is fine.</summary>
    public async Task DeleteAsync(string access, string fileId, CancellationToken ct)
    {
        using var reply = await RequestAsync(HttpMethod.Delete, $"{Api}/files/{Uri.EscapeDataString(fileId)}", access, null, ct);
        if (!reply.IsSuccessStatusCode && reply.StatusCode != HttpStatusCode.NotFound) throw await FailureAsync(reply, ct);
    }

    /// <summary>Best effort: Disconnect forgets the token either way.</summary>
    public async Task RevokeAsync(string token, CancellationToken ct)
    {
        try { using var _ = await http.PostAsync(RevokeEndpoint, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }), ct); }
        catch (HttpRequestException) { }
    }

    private async Task<JsonElement> TokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var reply = await http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), ct);
        if (reply.IsSuccessStatusCode) return await reply.Content.ReadFromJsonAsync<JsonElement>(ct);
        var body = await reply.Content.ReadAsStringAsync(ct);
        throw new GoogleDriveException(body.Contains("invalid_grant")
            ? "Google Drive access was removed or expired. Connect Google Drive again."
            : $"Google sign-in failed ({(int)reply.StatusCode}).");
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, string access, HttpContent? content, CancellationToken ct)
    {
        using var reply = await RequestAsync(method, url, access, content, ct);
        if (!reply.IsSuccessStatusCode) throw await FailureAsync(reply, ct);
        return await reply.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private Task<HttpResponseMessage> RequestAsync(HttpMethod method, string url, string access, HttpContent? content, CancellationToken ct,
        Action<HttpRequestMessage>? tweak = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        tweak?.Invoke(request);
        return http.SendAsync(request, ct);
    }

    private static async Task<GoogleDriveException> FailureAsync(HttpResponseMessage reply, CancellationToken ct)
    {
        var message = "";
        try { message = (await reply.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("error").GetProperty("message").GetString() ?? ""; }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or NotSupportedException) { }
        var quota = reply.StatusCode == HttpStatusCode.Forbidden && message.Contains("quota", StringComparison.OrdinalIgnoreCase);
        return new GoogleDriveException(quota ? "Google Drive is full." : $"Google Drive said {(int)reply.StatusCode}{(message.Length > 0 ? ": " + message : ".")}");
    }

    private static string Query(Dictionary<string, string> values) =>
        string.Join("&", values.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
}
