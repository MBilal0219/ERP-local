using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Printing;

/// <summary>Module 01d through the API: the report library, the letterhead, which report a document prints with, real prints.</summary>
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

    private static string S(JsonElement e, string name) => e.GetProperty(name).GetString()!;

    private static bool HasChrome => new[]
    {
        @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        "/usr/bin/chromium", "/usr/bin/google-chrome",
    }.Any(File.Exists);

    private async Task<(int Status, byte[] Bytes, string? Type)> PostPdfAsync(AuthClient c, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", c.AccessToken);
        using var http = factory.CreateApiClient();
        using var response = await http.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(), response.Content.Headers.ContentType?.MediaType);
    }

    [Fact(DisplayName = "Reports: default reports per company, made and saved, kept per company; defaults and reports in use not deleted; Viewer refused")]
    public async Task Library()
    {
        var t = await data.TwoTenantsAsync();
        var a = await LoginAsync(t.OwnerA.Email!);
        var b = await LoginAsync(t.OwnerB.Email!);

        var list = (await a.GetAsync("/api/print/reports")).Body.EnumerateArray().ToList();
        Assert.Equal(["Party ledger", "Sale invoice", "Voucher"], list.Select(r => r.GetProperty("name").GetString()));
        Assert.All(list, r => Assert.True(r.GetProperty("isSystem").GetBoolean()));
        var invoice = list.Single(r => r.GetProperty("source").GetString() == "sale-invoice");
        Assert.Equal(["A4", "A5", "Thermal80", "Thermal58", "B5"], invoice.GetProperty("templates").EnumerateArray().Select(x => x.GetProperty("paper").GetString()));
        Assert.Equal(3, (await a.GetAsync("/api/print/reports")).Body.GetArrayLength());   // made once

        var meta = (await a.GetAsync("/api/print/reports/meta")).Body;
        Assert.Contains(meta.GetProperty("sources").EnumerateArray(), s => s.GetProperty("key").GetString() == "party-ledger");
        Assert.Contains("dd/MM/yyyy", meta.GetProperty("dateFormats").EnumerateArray().Select(x => x.GetString()));
        var sample = (await a.GetAsync("/api/print/reports/sample?source=sale-invoice")).Body;
        Assert.Equal(4, sample.GetProperty("lists").GetProperty("items").GetArrayLength());

        // A new report from a blank template, saved; the name may not clash; a field the module lacks is refused.
        var starter = (await a.GetAsync("/api/print/reports/starter?source=voucher&paper=A5&blank=true")).Body;
        Assert.Equal(("A5", true), (starter.GetProperty("paper").GetString(), starter.GetProperty("isDefault").GetBoolean()));
        var template = JsonNode.Parse(starter.GetRawText())!.AsObject();
        template["top"]!["elements"] = new JsonArray(
            JsonNode.Parse("""{"id":"n","type":"Field","x":0,"y":0,"w":60,"h":6,"field":"doc.number","bold":true,"color":"#7a1f1f"}"""),
            JsonNode.Parse("""{"id":"d","type":"Field","x":70,"y":0,"w":40,"h":6,"field":"doc.date","dateFormat":"dd/MM/yyyy"}"""));
        var design = new JsonObject { ["version"] = 1, ["source"] = "voucher", ["templates"] = new JsonArray(template) };
        var made = await a.PostAsync("/api/print/reports", new { name = "  Short voucher  ", design });
        Assert.True(made.Status == 200, made.Body.ToString());
        Assert.Equal(("Short voucher", "#7A1F1F"), (made.Str("name"),
            made.Body.GetProperty("design").GetProperty("templates")[0].GetProperty("top").GetProperty("elements")[0].GetProperty("color").GetString()));
        Assert.Equal(400, (await a.PostAsync("/api/print/reports", new { name = "short VOUCHER", design })).Status);
        var wrong = JsonNode.Parse(design.ToJsonString())!;
        wrong["templates"]![0]!["top"]!["elements"]![0]!["field"] = "customer.name";
        var refused = await a.PostAsync("/api/print/reports", new { name = "Wrong", design = wrong });
        Assert.Equal(400, refused.Status);
        Assert.Contains("customer.name", refused.Body.ToString());
        var id = made.Str("id");
        var renamed = await a.PutAsync($"/api/print/reports/{id}", new { name = "Short voucher A5", design });
        Assert.Equal("Short voucher A5", renamed.Str("name"));
        Assert.Equal(400, (await a.PutAsync($"/api/print/reports/{id}", new { name = "x", design = new { version = 1, source = "sale-invoice", templates = design["templates"] } })).Status);

        // Preview on sample data, with the company's letterhead.
        await a.PutAsync("/api/print/letterhead", new { printName = "EAS <Brass>", nameUr = "ای اے ایس" });
        var sys = (await a.GetAsync($"/api/print/reports/{S(invoice, "id")}")).Body.GetProperty("design");
        var preview = await a.PostAsync("/api/print/reports/preview", new { design = sys, sample = "ManyRows" });
        Assert.True(preview.Status == 200, preview.Body.ToString());
        Assert.Contains("EAS &lt;Brass&gt;", preview.Str("html"));
        Assert.Contains("پیتل قبضہ", preview.Str("html"));

        // Vouchers print with it; then it is in use and stays. A default report is never deleted.
        Assert.Equal(400, (await a.PutAsync("/api/print/assignments/SaleInvoice", new { reportId = id })).Status);   // made for vouchers
        var assigned = await a.PutAsync("/api/print/assignments/Voucher", new { reportId = id });
        Assert.True(assigned.Status == 200, assigned.Body.ToString());
        Assert.Equal(id, assigned.Body.EnumerateArray().Single(x => x.GetProperty("kind").GetString() == "Voucher").GetProperty("reportId").GetString());
        Assert.Equal(400, (await a.DeleteAsync($"/api/print/reports/{id}")).Status);
        Assert.Equal(400, (await a.DeleteAsync($"/api/print/reports/{S(invoice, "id")}")).Status);
        await a.PutAsync("/api/print/assignments/Voucher", new { reportId = (Guid?)null });
        Assert.Equal(204, (await a.DeleteAsync($"/api/print/reports/{id}")).Status);
        Assert.Equal(404, (await a.GetAsync($"/api/print/reports/{id}")).Status);

        // The other company has only its own defaults and cannot reach A's reports.
        var bList = (await b.GetAsync("/api/print/reports")).Body.EnumerateArray().ToList();
        Assert.Equal(3, bList.Count);
        Assert.DoesNotContain(bList, r => r.GetProperty("id").GetString() == S(invoice, "id"));
        Assert.Equal(404, (await b.GetAsync($"/api/print/reports/{S(invoice, "id")}")).Status);
        Assert.Equal(404, (await b.PutAsync("/api/print/assignments/SaleInvoice", new { reportId = S(invoice, "id") })).Status);

        var viewer = await LoginAsync((await data.MemberWithRoleAsync(t.A.Id, "Viewer", "viewer")).Email!);
        Assert.Equal(403, (await viewer.GetAsync("/api/print/reports")).Status);
        Assert.Equal(403, (await viewer.PostAsync("/api/print/reports", new { name = "x", design })).Status);
        Assert.Equal(403, (await viewer.PutAsync("/api/print/letterhead", new { printName = "x" })).Status);
    }

    [Fact(DisplayName = "Letterhead: details and design saved per company; a text watermark needs its words; PDF on a blank page")]
    public async Task Letterhead()
    {
        var t = await data.TwoTenantsAsync();
        var a = await LoginAsync(t.OwnerA.Email!);
        var b = await LoginAsync(t.OwnerB.Email!);

        var start = (await a.GetAsync("/api/print/letterhead")).Body;
        Assert.NotEmpty(start.GetProperty("design").GetProperty("header").GetProperty("elements").EnumerateArray());
        var design = JsonNode.Parse(start.GetProperty("design").GetRawText())!;
        design["watermark"] = JsonNode.Parse("""{"kind":"Text","text":"PAID","opacity":12,"size":50,"angle":-30}""");
        var saved = await a.PutAsync("/api/print/letterhead", new { printName = "  EAS Brass  ", ntn = "1234567-8", email = "sales@eas.pk", design });
        Assert.True(saved.Status == 200, saved.Body.ToString());
        Assert.Equal(("EAS Brass", "PAID"), (saved.Str("printName"), saved.Body.GetProperty("design").GetProperty("watermark").GetProperty("text").GetString()));
        Assert.Equal(400, (await a.PutAsync("/api/print/letterhead", new { email = "not an email" })).Status);
        design["watermark"]!["text"] = " ";
        Assert.Equal(400, (await a.PutAsync("/api/print/letterhead", new { printName = "EAS Brass", design })).Status);
        // Details alone keep the design.
        var kept = await a.PutAsync("/api/print/letterhead", new { printName = "EAS Brass Works" });
        Assert.Equal("PAID", kept.Body.GetProperty("design").GetProperty("watermark").GetProperty("text").GetString());
        Assert.Null((await b.GetAsync("/api/print/letterhead")).Body.GetProperty("printName").GetString());
        Assert.Equal("None", (await b.GetAsync("/api/print/letterhead")).Body.GetProperty("design").GetProperty("watermark").GetProperty("kind").GetString());

        if (!HasChrome) return;
        var pdf = await PostPdfAsync(a, "/api/print/letterhead/pdf", new { design = kept.Body.GetProperty("design") });
        Assert.True(pdf.Status == 200, Encoding.UTF8.GetString(pdf.Bytes));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Bytes, 0, 4));
    }

    [Fact(DisplayName = "Printing: a voucher and a party ledger print with their report, the template chosen and the values asked; empty or off never prints")]
    public async Task RealPrints()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var a = await LoginAsync(t.OwnerA.Email!);
        var chart = (await a.GetAsync("/api/accounts/chart")).Body.EnumerateArray()
            .Where(n => n.GetProperty("isPostable").GetBoolean()).GroupBy(n => n.GetProperty("name").GetString()!)
            .ToDictionary(g => g.Key, g => g.First().GetProperty("id").GetGuid());
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
        var voucher = await a.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "CRV", date = today.ToString("yyyy-MM-dd"), narration = "Brass sold for cash",
            lines = new[] { new { accountId = chart["Main cash"], debit = 1250.5m, credit = 0m }, new { accountId = chart["Sales"], debit = 0m, credit = 1250.5m } },
        });
        Assert.True(voucher.Status is 200 or 201, voucher.Body.ToString());
        var vid = voucher.Str("id");

        // The default voucher report: its default template, with the real voucher's values.
        var options = (await a.GetAsync("/api/print/vouchers/options")).Body;
        Assert.Equal(["A4 voucher", "A5 voucher"], options.GetProperty("templates").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        var printed = await a.PostAsync($"/api/print/vouchers/{vid}", new { });
        Assert.True(printed.Status == 200, printed.Body.ToString());
        Assert.Contains("Brass sold for cash", printed.Str("html"));
        Assert.Contains("1,250.50", printed.Str("html"));
        Assert.Contains("CASH RECEIPT VOUCHER", printed.Str("html"));
        Assert.Equal("A4", printed.Str("paper"));
        var a5 = options.GetProperty("templates")[1].GetProperty("id").GetString();
        Assert.Equal("A5", (await a.PostAsync($"/api/print/vouchers/{vid}", new { templateId = a5 })).Str("paper"));

        // A report of the company's own that asks a value when printing; a template switched off is refused.
        var reports = (await a.GetAsync("/api/print/reports")).Body.EnumerateArray().ToList();
        var sys = (await a.GetAsync($"/api/print/reports/{S(reports.Single(r => r.GetProperty("source").GetString() == "voucher"), "id")}")).Body;
        var design = JsonNode.Parse(sys.GetProperty("design").GetRawText())!;
        design["prompts"] = JsonNode.Parse("""[{"key":"gate","label":"Gate pass no."}]""");
        design["templates"]![0]!["top"]!["elements"]!.AsArray().Add(JsonNode.Parse("""{"id":"gate","type":"Text","x":0,"y":0,"w":60,"h":5,"text":"Gate {{ask.gate}}"}"""));
        design["templates"]![1]!["active"] = false;
        var own = await a.PostAsync("/api/print/reports", new { name = "Gate voucher", design });
        Assert.True(own.Status == 200, own.Body.ToString());
        await a.PutAsync("/api/print/assignments/Voucher", new { reportId = own.Str("id") });
        var ownOptions = (await a.GetAsync("/api/print/vouchers/options")).Body;
        Assert.Equal(("Gate voucher", 1, "gate"), (ownOptions.GetProperty("reportName").GetString(), ownOptions.GetProperty("templates").GetArrayLength(),
            ownOptions.GetProperty("prompts")[0].GetProperty("key").GetString()));
        Assert.Contains("Gate G-15", (await a.PostAsync($"/api/print/vouchers/{vid}", new { values = new { gate = "G-15" } })).Str("html"));
        var off = await a.PostAsync($"/api/print/vouchers/{vid}", new { templateId = a5 });
        Assert.Equal(("print_nothing_to_print", 400), (off.Code, off.Status));

        // The party ledger of the cash account: its entries, the opening and closing, grouped by month.
        var ledger = await a.PostAsync("/api/print/ledger", new { accountId = chart["Main cash"], from = today.AddDays(-40).ToString("yyyy-MM-dd"), to = today.ToString("yyyy-MM-dd") });
        Assert.True(ledger.Status == 200, ledger.Body.ToString());
        Assert.Contains("Main cash", ledger.Str("html"));
        Assert.Contains(today.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture), ledger.Str("html"));
        Assert.Equal(400, (await a.PostAsync("/api/print/ledger", new { accountId = chart["Main cash"], from = "2026-12-10", to = "2026-12-01" })).Status);

        // The other company cannot print A's voucher.
        var other = await LoginAsync(t.OwnerB.Email!);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        Assert.Equal(404, (await other.PostAsync($"/api/print/vouchers/{vid}", new { })).Status);

        if (!HasChrome) return;
        foreach (var (url, body) in new (string, object)[]
                 {
                     ($"/api/print/vouchers/{vid}/pdf", new { values = new { gate = "G-15" } }),
                     ("/api/print/ledger/pdf", new { accountId = chart["Main cash"], from = today.AddDays(-40).ToString("yyyy-MM-dd"), to = today.ToString("yyyy-MM-dd") }),
                 })
        {
            var pdf = await PostPdfAsync(a, url, body);
            Assert.True(pdf.Status == 200, Encoding.UTF8.GetString(pdf.Bytes));
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Bytes, 0, 4));
        }
        // Every template of the default invoice report as a PDF on sample data: sheets, and rolls as long as their content.
        var invoice = (await a.GetAsync($"/api/print/reports/{S(reports.Single(r => r.GetProperty("source").GetString() == "sale-invoice"), "id")}")).Body.GetProperty("design");
        foreach (var tpl in invoice.GetProperty("templates").EnumerateArray())
        {
            var pdf = await PostPdfAsync(a, "/api/print/reports/preview/pdf", new { design = invoice, templateId = tpl.GetProperty("id").GetString(), sample = "ManyRows" });
            Assert.True(pdf.Status == 200, Encoding.UTF8.GetString(pdf.Bytes));
            Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf.Bytes, 0, 4));
        }
    }
}
