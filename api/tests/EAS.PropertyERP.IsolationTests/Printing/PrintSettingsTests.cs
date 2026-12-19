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

    [Fact(DisplayName = "Print design: Classic until saved; a ready design adjusted and saved per company; bad values refused; layout switches kept")]
    public async Task Design()
    {
        var t = await data.TwoTenantsAsync();
        var a = await LoginAsync(t.OwnerA.Email!);
        var b = await LoginAsync(t.OwnerB.Email!);

        var item = await a.GetAsync("/api/print/design");
        Assert.Equal(200, item.Status);
        Assert.False(item.Body.GetProperty("saved").GetBoolean());
        Assert.Equal("Classic", item.Body.GetProperty("design").GetProperty("preset").GetString());
        Assert.Equal(["Classic", "Modern", "Minimal"], item.Body.GetProperty("presets").EnumerateArray().Select(p => p.GetProperty("preset").GetString()));

        // Minimal, with a custom letterhead and a new colour.
        var minimal = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(item.Body.GetProperty("presets")[2].GetRawText())!;
        var design = minimal.ToDictionary(k => k.Key, k => (object)k.Value);
        design["color"] = "#7a1f1f";
        design["header"] = "Custom";
        var saved = await a.PutAsync("/api/print/design", design);
        Assert.True(saved.Status == 200, saved.Body.ToString());
        Assert.True(saved.Body.GetProperty("saved").GetBoolean());
        Assert.Equal("#7A1F1F", saved.Body.GetProperty("design").GetProperty("color").GetString());
        Assert.Equal("Custom", saved.Body.GetProperty("design").GetProperty("header").GetString());

        design["color"] = "red";
        Assert.Equal(400, (await a.PutAsync("/api/print/design", design)).Status);
        design["color"] = "#7A1F1F";
        design["nameSize"] = 99;
        Assert.Equal(400, (await a.PutAsync("/api/print/design", design)).Status);

        // The other company still has the Classic design.
        Assert.False((await b.GetAsync("/api/print/design")).Body.GetProperty("saved").GetBoolean());

        // A document's layout switches and watermark are kept; a text watermark needs its words.
        var layout = new { margins = "Large", amountInWords = false, showSku = false, previousBalance = true, bankDetails = true, stampBox = true, qr = true,
            pageNumbers = true, watermark = new { kind = "Text", text = "PAID", opacity = 10, size = 50, angle = -30 } };
        var withLayout = await a.PutAsync("/api/print/settings/SaleInvoice", new
        {
            paper = "A4", title = (string?)null, showLogo = true, showUrdu = true, terms = (string?)null, footer = (string?)null,
            signatures = Array.Empty<string>(), copies = 1, layout,
        });
        Assert.True(withLayout.Status == 200, withLayout.Body.ToString());
        var l = withLayout.Body.GetProperty("layout");
        Assert.Equal(("Large", "PAID", false), (l.GetProperty("margins").GetString(), l.GetProperty("watermark").GetProperty("text").GetString(),
            l.GetProperty("amountInWords").GetBoolean()));
        var noWords = new { paper = "A4", copies = 1, showLogo = true, showUrdu = true, layout = layout with { watermark = layout.watermark with { text = " " } } };
        Assert.Equal(400, (await a.PutAsync("/api/print/settings/SaleInvoice", noWords)).Status);

        var viewer = await LoginAsync((await data.MemberWithRoleAsync(t.A.Id, "Viewer", "viewer")).Email!);
        Assert.Equal(403, (await viewer.GetAsync("/api/print/design")).Status);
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
        Assert.Contains("class=\"thermal ", html);
        Assert.Equal("Thermal80", preview.Str("paper"));
        Assert.Equal(400, (await a.PostAsync("/api/print/preview", new { kind = "Voucher", settings = Settings(copies: 0) })).Status);

        // An unsaved design and a blank letterhead.
        var design = (await a.GetAsync("/api/print/design")).Body.GetProperty("presets")[1];
        var modern = await a.PostAsync("/api/print/preview", new { kind = "SaleInvoice", settings = Settings("A4", 1), design, blank = true });
        Assert.True(modern.Status == 200, modern.Body.ToString());
        Assert.Contains("p-modern", modern.Str("html"));
        Assert.DoesNotContain("Al-Madina Hardware", modern.Str("html"));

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
