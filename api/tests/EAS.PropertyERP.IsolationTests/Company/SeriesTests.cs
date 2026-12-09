using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Company;

/// <summary>Series engine — document numbering per type and branch, with resets, previews and the guards of the setup page.</summary>
[Collection(ApiCollection.Name)]
public sealed class SeriesTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static async Task<Guid> AccountAsync(AuthClient c, string name) =>
        (await c.GetAsync("/api/accounts/chart")).Body.EnumerateArray()
            .First(n => n.GetProperty("name").GetString() == name && n.GetProperty("isPostable").GetBoolean()).GetProperty("id").GetGuid();

    private static Task<ApiResult> CashReceiptAsync(AuthClient c, Guid cash, Guid sales, Guid? branchId = null) =>
        c.PostAsync("/api/accounts/vouchers", new
        {
            voucherType = "CRV", branchId, date = Today.ToString("yyyy-MM-dd"), narration = "series test",
            lines = new[] { new { accountId = cash, debit = 100m, credit = 0m }, new { accountId = sales, debit = 0m, credit = 100m } },
        });

    private static IEnumerable<JsonElement> Series(ApiResult list) => list.Body.GetProperty("series").EnumerateArray();

    private static object Body(string type, string name, string prefix, string reset, Guid? branchId = null, bool active = true, int digits = 5) =>
        new { branchId, documentType = type, name, prefix, digits, reset, isActive = active };

    [Fact(DisplayName = "Default voucher series: TYPE-{FY}-00001 for every branch; the preview shows the next number without taking it")]
    public async Task Defaults()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var (cash, sales) = (await AccountAsync(owner, "Main cash"), await AccountAsync(owner, "Sales"));

        var first = await CashReceiptAsync(owner, cash, sales);
        Assert.Equal(201, first.Status);
        Assert.Matches(@"^CRV-\d{4}-00001$", first.Str("voucherNo"));
        var fy = first.Str("voucherNo")[4..8];

        var preview = await owner.GetAsync("/api/series/next?type=CRV");
        Assert.Equal($"CRV-{fy}-00002", preview.Str("text"));
        Assert.Equal($"CRV-{fy}-00002", (await owner.GetAsync("/api/series/next?type=CRV")).Str("text"));   // a preview reserves nothing

        var list = await owner.GetAsync("/api/series");
        Assert.Equal(200, list.Status);
        Assert.Contains(list.Body.GetProperty("types").EnumerateArray(), x => x.GetProperty("code").GetString() == "CQR");
        var crv = Series(list).Single(s => s.GetProperty("documentType").GetString() == "CRV");
        Assert.Equal(("CRV-{FY}-", "FiscalYear", true, $"CRV-{fy}-00002"),
            (crv.Str("prefix"), crv.Str("reset"), crv.GetProperty("used").GetBoolean(), crv.Str("next")));
        Assert.Equal(JsonValueKind.Null, crv.GetProperty("branchId").ValueKind);
        Assert.Equal($"CRV-{fy}-00002", (await CashReceiptAsync(owner, cash, sales)).Str("voucherNo"));

        // Tenant B sees only its own series and cannot touch A's.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Accounts);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.DoesNotContain(Series(await ownerB.GetAsync("/api/series")), s => s.Str("id") == crv.Str("id"));
        Assert.Equal(404, (await ownerB.PutAsync($"/api/series/{crv.Str("id")}", Body("CRV", "Hijack", "X-", "Never"))).Status);
        Assert.Equal(404, (await ownerB.DeleteAsync($"/api/series/{crv.Str("id")}")).Status);
    }

    [Fact(DisplayName = "Branch series wins over the all-branches one; monthly reset; setup guards (pattern, clash, one active, used)")]
    public async Task BranchSeriesAndGuards()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var (cash, sales) = (await AccountAsync(owner, "Main cash"), await AccountAsync(owner, "Sales"));
        var shop = (await owner.PostAsync("/api/branches", new { code = "LHR-2", name = "Lahore shop" })).Body.GetProperty("id").GetGuid();
        var all = Series(await owner.GetAsync("/api/series")).Single(s => s.Str("documentType") == "CRV");

        // The pattern must carry what its reset needs, and two series may never print the same numbers.
        Assert.Equal("series_invalid", (await owner.PostAsync("/api/series", Body("CRV", "Shop", "LHR-CR-", "FiscalYear", shop))).Code);
        Assert.Equal("series_invalid", (await owner.PostAsync("/api/series", Body("CRV", "Shop", "LHR-{MM}-", "Month", shop))).Code);
        Assert.Equal("series_invalid", (await owner.PostAsync("/api/series", Body("CRV", "Shop", "LHR {YY}", "Never", shop))).Code);
        Assert.Equal("series_prefix_taken", (await owner.PostAsync("/api/series", Body("CRV", "Shop", "CRV-{FY}-", "FiscalYear", shop))).Code);
        Assert.Equal("series_active_exists", (await owner.PostAsync("/api/series", Body("CRV", "Second", "ALL-CR-{FY}-", "FiscalYear"))).Code);

        var created = await owner.PostAsync("/api/series", Body("CRV", "Lahore shop receipts", "LHR-CR-{YY}{MM}-", "Month", shop, digits: 4));
        Assert.Equal(201, created.Status);
        var shopSeries = created.Str("id");
        var month = $"{Today.Year % 100:00}{Today.Month:00}";

        Assert.Equal($"LHR-CR-{month}-0001", (await CashReceiptAsync(owner, cash, sales, shop)).Str("voucherNo"));
        Assert.Equal($"LHR-CR-{month}-0002", (await CashReceiptAsync(owner, cash, sales, shop)).Str("voucherNo"));
        Assert.EndsWith("-00001", (await CashReceiptAsync(owner, cash, sales)).Str("voucherNo"));   // head office keeps the default series
        Assert.Equal($"LHR-CR-{month}-0003", (await owner.GetAsync($"/api/series/next?type=CRV&branchId={shop}")).Str("text"));

        // Once numbers are taken: no delete, no new reset; prefix and digits may still change.
        Assert.Equal("series_in_use", (await owner.DeleteAsync($"/api/series/{shopSeries}")).Code);
        Assert.Equal("series_invalid", (await owner.PutAsync($"/api/series/{shopSeries}", Body("CRV", "Shop", "LHR-CR-{FY}-", "FiscalYear", shop))).Code);
        var edited = await owner.PutAsync($"/api/series/{shopSeries}", Body("CRV", "Shop", "LS-{YY}{MM}-", "Month", shop, digits: 3));
        Assert.Equal(200, edited.Status);
        Assert.Equal($"LS-{month}-003", (await CashReceiptAsync(owner, cash, sales, shop)).Str("voucherNo"));

        // Turned off: the shop falls back to the all-branches series; with that off too, posting is refused (never a made-up number).
        Assert.Equal(200, (await owner.PutAsync($"/api/series/{shopSeries}", Body("CRV", "Shop", "LS-{YY}{MM}-", "Month", shop, active: false, digits: 3))).Status);
        Assert.EndsWith("-00002", (await CashReceiptAsync(owner, cash, sales, shop)).Str("voucherNo"));
        Assert.Equal(200, (await owner.PutAsync($"/api/series/{all.Str("id")}", Body("CRV", "Cash receipts", "CRV-{FY}-", "FiscalYear", active: false))).Status);
        Assert.Equal("series_missing", (await CashReceiptAsync(owner, cash, sales)).Code);
        Assert.Equal("series_missing", (await owner.GetAsync("/api/series/next?type=CRV")).Code);

        // An unused series can be deleted.
        var unused = await owner.PostAsync("/api/series", Body("CPV", "Shop payments", "LHR-CP-", "Never", shop));
        Assert.Equal(201, unused.Status);
        Assert.Equal(204, (await owner.DeleteAsync($"/api/series/{unused.Str("id")}")).Status);
    }
}

internal static class SeriesJson
{
    public static string Str(this JsonElement e, string name) => e.GetProperty(name).GetString()!;
}
