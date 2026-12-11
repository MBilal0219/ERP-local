using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace EAS.PropertyERP.IsolationTests.Harness;

public sealed record ApiResult(int Status, JsonElement Body, string? RefreshCookie)
{
    public string? Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var c) ? c.GetString() : null;
    public string Str(string name) => Body.GetProperty(name).GetString()!;
}

/// <summary>Minimal browser-like client: bearer token in memory, refresh cookie handled explicitly.</summary>
public sealed class AuthClient(HttpClient http)
{
    public string? AccessToken { get; set; }
    public string? RefreshCookie { get; set; }

    public async Task<ApiResult> PostAsync(string path, object? body = null, string? bearer = null, IDictionary<string, string>? headers = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body ?? new { }) };
        return await SendAsync(request, bearer, headers);
    }

    public async Task<ApiResult> GetAsync(string path, string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        return await SendAsync(request, bearer, null);
    }

    public async Task<ApiResult> PutAsync(string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        return await SendAsync(request, null, null);
    }

    public async Task<ApiResult> DeleteAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, path);
        return await SendAsync(request, null, null);
    }

    /// <summary>Uploads a file as the multipart field "file".</summary>
    public async Task<ApiResult> PostFileAsync(string path, byte[] bytes, string fileName)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", fileName } };
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        return await SendAsync(request, null, null);
    }

    /// <summary>A download: the status and the raw bytes.</summary>
    public async Task<(int Status, byte[] Bytes, string? ContentType)> GetBytesAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (AccessToken is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await http.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(), response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>Sends a prepared request with the bearer token; returns only the status code.</summary>
    public async Task<int> SendRawAsync(HttpRequestMessage request) => (await SendAsync(request, null, null)).Status;

    public async Task<ApiResult> LoginAsync(string email, string password = TestData.Password)
    {
        var result = await PostAsync("/api/auth/login", new { email, password });
        if (result.Status == 200 && result.Body.GetProperty("requiresTenantSelection").GetBoolean() == false)
            AccessToken = result.Str("accessToken");
        return result;
    }

    private async Task<ApiResult> SendAsync(HttpRequestMessage request, string? bearer, IDictionary<string, string>? headers)
    {
        var token = bearer ?? AccessToken;
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (RefreshCookie is not null) request.Headers.Add("Cookie", $"eas_rt={RefreshCookie}");
        foreach (var (k, v) in headers ?? new Dictionary<string, string>()) request.Headers.TryAddWithoutValidation(k, v);

        using var response = await http.SendAsync(request);
        string? cookie = null;
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            var raw = values.FirstOrDefault(v => v.StartsWith("eas_rt=", StringComparison.Ordinal));
            if (raw is not null)
            {
                cookie = raw["eas_rt=".Length..raw.IndexOf(';')];
                RefreshCookie = cookie.Length == 0 ? null : cookie;
            }
        }

        var text = await response.Content.ReadAsStringAsync();
        var body = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        if ((int)response.StatusCode == 200 && body.ValueKind == JsonValueKind.Object && body.TryGetProperty("accessToken", out var at) && at.ValueKind == JsonValueKind.String)
            AccessToken = at.GetString();
        return new ApiResult((int)response.StatusCode, body, cookie);
    }
}
