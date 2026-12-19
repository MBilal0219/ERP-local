using System.Text;
using System.Text.Json;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>Module 01d: the letterhead, per-document print settings and the preview, through the API.</summary>
[Collection(ApiCollection.Name)]
public sealed class PrintSettingsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static object Settings(string paper = "A5", int copies = 2, string? title = "Bill") => new
    {
        paper, title, showLogo = true, showUrdu = true, terms = "No returns after 7 days.", footer = "Thank you", signatures = new[] { "Received by" }, copies,
    };

    [Fact(DisplayName = "Print settings: letterhead and document settings save per company; defaults until saved; bad values refused; Viewer refused")]
    public async Task SaveAndIsolate()
    {
        var t = await data.TwoTenantsAsync();
        var a = await LoginAsync(t.OwnerA.Email!);
        var b = await LoginAsync(t.OwnerB.Email!);

        var defaults = (await a.GetAsync("/api/print/settings")).Body.EnumerateArray().ToList();
        Assert.Equal(["Voucher", "SaleInvoice"], defaults.Select(d => d.GetProperty("kind").GetString()));
        Assert.All(defaults, d => Assert.False(d.GetProperty("saved").GetBoolean()));
        Assert.Equal(3, defaults[0].GetProperty("signatures").GetArrayLength());

        var lh = await a.PutAsync("/api/print/letterhead", new { printName = "  EAS Brass  ", nameUr = "ای اے ایس", ntn = "1234567-8", email = "sales@eas.pk" });
        Assert.True(lh.Status == 200, lh.Body.ToString());
        Assert.Equal("EAS Brass", lh.Str("printName"));
        Assert.Equal(400, (await a.PutAsync("/api/print/letterhead", new { email = "not an email" })).Status);
        Assert.Equal(400, (await a.PutAsync("/api/print/letterhead", new { ntn = new string('9', 31) })).Status);

        var saved = await a.PutAsync("/api/print/settings/SaleInvoice", Settings());
        Assert.True(saved.Status == 200, saved.Body.ToString());
        Assert.Equal(("A5", 2, true), (saved.Str("paper"), saved.Body.GetProperty("copies").GetInt32(), saved.Body.GetProperty("saved").GetBoolean()));
        Assert.Equal(400, (await a.PutAsync("/api/print/settings/SaleInvoice", Settings(copies: 4))).Status);
        Assert.Equal(400, (await a.PutAsync("/api/print/settings/SaleInvoice", Settings(title: new string('x', 61)))).Status);

        // The other company sees only its own (defaults).
        Assert.Null((await b.GetAsync("/api/print/letterhead")).Body.GetProperty("printName").GetString());
        var bInvoice = (await b.GetAsync("/api/print/settings")).Body.EnumerateArray().Single(d => d.GetProperty("kind").GetString() == "SaleInvoice");
        Assert.False(bInvoice.GetProperty("saved").GetBoolean());

        var viewer = await LoginAsync((await data.MemberWithRoleAsync(t.A.Id, "Viewer", "viewer")).Email!);
        Assert.Equal(403, (await viewer.GetAsync("/api/print/settings")).Status);
        Assert.Equal(403, (await viewer.PutAsync("/api/print/letterhead", new { printName = "x" })).Status);
    }

    [Fact(DisplayName = "Print preview: unsaved settings on sample data with the company's letterhead; PDF when Chrome is present")]
    public async Task Preview()
    {
        var t = await data.TwoTenantsAsync();
        var a = await LoginAsync(t.OwnerA.Email!);
        await a.PutAsync("/api/print/letterhead", new { printName = "EAS <Brass>", nameUr = "ای اے ایس" });

        var preview = await a.PostAsync("/api/print/preview", new { kind = "SaleInvoice", settings = Settings("Thermal80", 1) });
        Assert.True(preview.Status == 200, preview.Body.ToString());
        var html = preview.Str("html");
        Assert.Contains("EAS &lt;Brass&gt;", html);
        Assert.Contains("ای اے ایس", html);
        Assert.Contains("Bill", html);
        Assert.Contains("class=\"thermal\"", html);
        Assert.Equal("Thermal80", preview.Str("paper"));
        Assert.Equal(400, (await a.PostAsync("/api/print/preview", new { kind = "Voucher", settings = Settings(copies: 0) })).Status);

        if (!new[] { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                "/usr/bin/chromium", "/usr/bin/google-chrome" }.Any(File.Exists)) return;
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/print/preview/pdf")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { kind = "Voucher", settings = Settings("A4", 1) }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", a.AccessToken);
        using var http = factory.CreateApiClient();
        using var response = await http.SendAsync(request);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
    }
}
