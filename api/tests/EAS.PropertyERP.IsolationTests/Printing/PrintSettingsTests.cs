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

    [Fact(DisplayName = "Print templates: made from a ready design or a copy, saved, chosen per document, kept per company; in use not deleted")]
    public async Task Templates()
    {
        var t = await data.TwoTenantsAsync();
        var a = await LoginAsync(t.OwnerA.Email!);
        var b = await LoginAsync(t.OwnerB.Email!);

        Assert.Empty((await a.GetAsync("/api/print/templates")).Body.EnumerateArray());
        var meta = (await a.GetAsync("/api/print/templates/meta")).Body;
        Assert.Equal(["SalesInvoice", "Voucher", "Letterhead", "Blank"], meta.GetProperty("starters").EnumerateArray().Select(p => p.GetProperty("key").GetString()));
        Assert.Contains(meta.GetProperty("fields").GetProperty("SaleInvoice").EnumerateArray(), f => f.GetProperty("key").GetString() == "customer.name");

        var blank = await a.PostAsync("/api/print/templates", new { name = "  Plain  " });
        Assert.True(blank.Status == 200, blank.Body.ToString());
        Assert.Equal(("Plain", "Blank", "A4"), (blank.Str("name"), blank.Body.GetProperty("design").GetProperty("starter").GetString(),
            blank.Body.GetProperty("design").GetProperty("page").GetProperty("format").GetString()));
        Assert.Empty(blank.Body.GetProperty("design").GetProperty("elements").EnumerateArray());
        var modern = await a.PostAsync("/api/print/templates", new { name = "Shop bill", starter = "SalesInvoice", format = "A5" });
        Assert.True(modern.Status == 200, modern.Body.ToString());
        Assert.Equal(148, modern.Body.GetProperty("design").GetProperty("page").GetProperty("width").GetInt32());
        Assert.NotEmpty(modern.Body.GetProperty("design").GetProperty("elements").EnumerateArray());
        Assert.Equal(400, (await a.PostAsync("/api/print/templates", new { name = "shop BILL" })).Status);
        Assert.Equal(400, (await a.PostAsync("/api/print/templates", new { name = " " })).Status);
        Assert.Equal(400, (await a.PostAsync("/api/print/templates", new { name = "x", starter = "Nope" })).Status);
        var copy = await a.PostAsync("/api/print/templates", new { name = "Shop bill 2", copyOf = modern.Str("id") });
        Assert.Equal(modern.Body.GetProperty("design").GetProperty("elements").GetArrayLength(), copy.Body.GetProperty("design").GetProperty("elements").GetArrayLength());

        // A ready design on any page, for Reset.
        var receipt = (await a.GetAsync("/api/print/templates/starters/Voucher?format=Thermal80")).Body;
        Assert.Equal(("Voucher", 80), (receipt.GetProperty("doc").GetString(), receipt.GetProperty("page").GetProperty("width").GetInt32()));
        Assert.Equal(404, (await a.GetAsync("/api/print/templates/starters/Nope")).Status);

        // Save: one element added and one moved; the name may not clash; a bad colour is refused.
        var design = JsonSerializer.Deserialize<Dictionary<string, object>>(blank.Body.GetProperty("design").GetRawText())!;
        design["elements"] = new object[]
        {
            new { id = "t1", type = "Text", x = 20, y = 30, w = 80, h = 10, text = "{{company.name}}", style = new { fontSize = 14, bold = true, color = "#7a1f1f" } },
            new { id = "u1", type = "Text", x = 110, y = 30, w = 70, h = 10, text = "{{company.nameUr}}", style = new { font = "Urdu", dir = "Rtl", align = "Right" } },
        };
        var saved = await a.PutAsync($"/api/print/templates/{blank.Str("id")}", new { name = "Plain", design });
        Assert.True(saved.Status == 200, saved.Body.ToString());
        var el = saved.Body.GetProperty("design").GetProperty("elements");
        Assert.Equal(("#7A1F1F", 20), (el[0].GetProperty("style").GetProperty("color").GetString(), el[0].GetProperty("x").GetInt32()));
        Assert.Equal(400, (await a.PutAsync($"/api/print/templates/{blank.Str("id")}", new { name = "Shop bill", design })).Status);
        var bad = new Dictionary<string, object>(design) { ["elements"] = new object[] { new { id = "t1", type = "Text", x = 0, y = 0, w = 10, h = 10, style = new { color = "red" } } } };
        Assert.Equal(400, (await a.PutAsync($"/api/print/templates/{blank.Str("id")}", new { name = "Plain", design = bad })).Status);

        // Drawn on sample data with the company's letterhead: the page to edit on and the document as it prints.
        await a.PutAsync("/api/print/letterhead", new { printName = "EAS <Brass>", nameUr = "ای اے ایس" });
        var edit = await a.PostAsync("/api/print/templates/render", new { design, variant = "Normal", seed = 3 });
        Assert.True(edit.Status == 200, edit.Body.ToString());
        Assert.Contains("EAS &lt;Brass&gt;", edit.Str("html"));
        Assert.Contains("ای اے ایس", edit.Str("html"));
        Assert.Contains("data-id=\"u1\"", edit.Str("html"));
        var print = await a.PostAsync("/api/print/templates/render", new { design = modern.Body.GetProperty("design"), variant = "ManyRows", mode = "Print" });
        Assert.Contains("class=\"cv print\"", print.Str("html"));

        // A document's default template; one in use is not deleted.
        var invoice = await a.PutAsync("/api/print/settings/SaleInvoice", new
        {
            paper = "A4", showLogo = true, showUrdu = true, signatures = Array.Empty<string>(), copies = 1, templateId = modern.Str("id"),
        });
        Assert.True(invoice.Status == 200, invoice.Body.ToString());
        Assert.Equal(modern.Str("id"), invoice.Str("templateId"));
        var list = (await a.GetAsync("/api/print/templates")).Body.EnumerateArray().ToList();
        Assert.Equal(["Plain", "Shop bill", "Shop bill 2"], list.Select(x => x.GetProperty("name").GetString()));
        Assert.Equal(("SaleInvoice", "A5"), (list[1].GetProperty("doc").GetString(), list[1].GetProperty("format").GetString()));
        Assert.Equal(["SaleInvoice"], list[1].GetProperty("usedBy").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(400, (await a.DeleteAsync($"/api/print/templates/{modern.Str("id")}")).Status);
        Assert.Equal(204, (await a.DeleteAsync($"/api/print/templates/{copy.Str("id")}")).Status);
        Assert.Equal(404, (await a.GetAsync($"/api/print/templates/{copy.Str("id")}")).Status);

        // The other company sees none of it and cannot use it.
        Assert.Empty((await b.GetAsync("/api/print/templates")).Body.EnumerateArray());
        Assert.Equal(404, (await b.GetAsync($"/api/print/templates/{modern.Str("id")}")).Status);
        Assert.Equal(404, (await b.PutAsync("/api/print/settings/Voucher", new
        {
            paper = "A4", showLogo = true, showUrdu = true, signatures = Array.Empty<string>(), copies = 1, templateId = modern.Str("id"),
        })).Status);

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
        Assert.Equal(403, (await viewer.GetAsync("/api/print/templates")).Status);
        Assert.Equal(403, (await viewer.PostAsync("/api/print/templates", new { name = "x" })).Status);
        Assert.Equal(403, (await viewer.PostAsync("/api/print/templates/render", new { design })).Status);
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

        // A blank letterhead to write on.
        var blank = await a.PostAsync("/api/print/preview", new { kind = "SaleInvoice", settings = Settings("A4", 1), blank = true });
        Assert.True(blank.Status == 200, blank.Body.ToString());
        Assert.DoesNotContain("Al-Madina Hardware", blank.Str("html"));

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

        // A designed template as a PDF: on a sheet, and on a roll as long as its content.
        foreach (var format in new[] { "A4", "Thermal80" })
        {
            var design = (await a.GetAsync($"/api/print/templates/starters/SalesInvoice?format={format}")).Body;
            var pdfRequest = new HttpRequestMessage(HttpMethod.Post, "/api/print/templates/render/pdf")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { design, variant = "ManyRows" }), Encoding.UTF8, "application/json"),
            };
            pdfRequest.Headers.Authorization = new("Bearer", a.AccessToken);
            using var pdf = await http.SendAsync(pdfRequest);
            var pdfBytes = await pdf.Content.ReadAsByteArrayAsync();
            Assert.True(pdf.IsSuccessStatusCode, Encoding.UTF8.GetString(pdfBytes));
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));
        }
    }
}
