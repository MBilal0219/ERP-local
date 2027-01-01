using System.Net;
using System.Text;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Platform.Backups;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace EAS.PropertyERP.IsolationTests.Platform;

[Collection(ApiCollection.Name)]
public sealed class GoogleDriveTests(ApiFactory factory)
{
    [Fact(DisplayName = "Drive upload: resumable chunks of 8 MB with the right ranges; a trashed folder is made again")]
    public async Task UploadInChunks()
    {
        var google = new FakeGoogle();
        var drive = new GoogleDrive(new HttpClient(google), Options.Create(new GoogleDriveOptions { ClientId = "id", ClientSecret = "s" }));
        var path = Path.Combine(Path.GetTempPath(), $"eas-drive-{Guid.NewGuid():N}.zip");
        await File.WriteAllBytesAsync(path, new byte[GoogleDrive.ChunkBytes * 2 + 1000]);
        try
        {
            Assert.Equal("access-1", await drive.AccessTokenAsync("refresh-1", default));
            Assert.Equal("new-folder", await drive.EnsureFolderAsync("access-1", "old-folder", default));   // old one is in the trash
            var sent = new List<long>();
            Assert.Equal("file-9", await drive.UploadAsync("access-1", "new-folder", path, sent.Add, default));

            var total = GoogleDrive.ChunkBytes * 2 + 1000;
            Assert.Equal([$"bytes 0-{GoogleDrive.ChunkBytes - 1}/{total}", $"bytes {GoogleDrive.ChunkBytes}-{GoogleDrive.ChunkBytes * 2 - 1}/{total}",
                $"bytes {GoogleDrive.ChunkBytes * 2}-{total - 1}/{total}"], google.Ranges);
            Assert.Equal([GoogleDrive.ChunkBytes, GoogleDrive.ChunkBytes * 2, (long)total], sent);
            Assert.All(google.Authorized, a => Assert.Equal("Bearer access-1", a));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "Drive connect: a forged callback state ends on the Backups page with an error; no client = clear 400")]
    public async Task ConnectGuards()
    {
        var browser = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var reply = await browser.GetAsync("/api/auth/google-drive/callback?code=abc&state=forged");
        Assert.Equal(HttpStatusCode.Redirect, reply.StatusCode);
        Assert.StartsWith("/platform/backups?drive=error", reply.Headers.Location!.OriginalString);

        var admin = await new TestData(factory).UserAsync("drive-admin", platformAdmin: true);
        var platform = new AuthClient(factory.CreateApiClient());
        await platform.LoginAsync(admin.Email!);
        Assert.Equal("drive_not_configured", (await platform.PostAsync("/api/platform/backups/google/connect", new { })).Code);
        Assert.False((await platform.GetAsync("/api/platform/backups/settings")).Body.GetProperty("driveConfigured").GetBoolean());
    }

    /// <summary>Plays Google: token, folder check (trashed), folder create, resumable start, three chunks.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        public List<string> Ranges { get; } = [];
        public List<string> Authorized { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            if (request.Headers.Authorization is { } auth) Authorized.Add(auth.ToString());
            if (url.StartsWith("https://oauth2.googleapis.com/token"))
                return Json("""{"access_token":"access-1","expires_in":3599}""");
            if (url.Contains("/files/old-folder"))
                return Json("""{"id":"old-folder","trashed":true}""");
            if (request.Method == HttpMethod.Post && url.StartsWith("https://www.googleapis.com/drive/v3/files"))
                return Json("""{"id":"new-folder"}""");
            if (url.Contains("uploadType=resumable"))
            {
                var start = new HttpResponseMessage(HttpStatusCode.OK);
                start.Headers.Location = new Uri("https://upload.example/session-1");
                return start;
            }
            if (url == "https://upload.example/session-1")
            {
                var range = request.Content!.Headers.ContentRange!;
                Ranges.Add(range.ToString());
                await request.Content.ReadAsByteArrayAsync(ct);
                return range.To + 1 == range.Length ? Json("""{"id":"file-9"}""") : new HttpResponseMessage((HttpStatusCode)308);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
