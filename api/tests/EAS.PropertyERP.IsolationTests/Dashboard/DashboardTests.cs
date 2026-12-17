using System.Text.Json;
using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Dashboard;

/// <summary>The dashboard parts per module: real figures, scoped to the caller's branches and stores.</summary>
[Collection(ApiCollection.Name)]
public sealed class DashboardTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    [Theory(DisplayName = "Report period: compared with the period before it")]
    [InlineData("2026-12-01", "2026-12-17", "2026-11-01", "2026-11-17")]   // month so far
    [InlineData("2026-11-01", "2026-11-30", "2026-10-01", "2026-10-31")]   // a whole month
    [InlineData("2026-10-01", "2026-12-17", "2026-07-01", "2026-09-17")]   // quarter so far
    [InlineData("2026-01-01", "2026-12-17", "2025-01-01", "2025-12-17")]   // year so far
    [InlineData("2026-03-01", "2026-03-31", "2026-02-01", "2026-02-28")]   // month end clamps
    [InlineData("2026-12-10", "2026-12-16", "2026-12-03", "2026-12-09")]   // any other span: the same days before
    public void PreviousPeriod(string from, string to, string previousFrom, string previousTo)
    {
        var p = new ReportPeriod(DateOnly.Parse(from), DateOnly.Parse(to));
        Assert.Equal((DateOnly.Parse(previousFrom), DateOnly.Parse(previousTo)), (p.PreviousFrom, p.PreviousTo));
        Assert.Equal([new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1)], new ReportPeriod(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 5)).TrendMonths(2));
    }

    [Fact(DisplayName = "Dashboard: stock by store with low items, purchases by branch; a branch user sees only their branch and its stores")]
    public async Task ScopedFigures()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var stores = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, Id);
        var raw = stores["Raw store"];
        var branch2 = await data.BranchAsync(t.A.Id, "B2");
        var b2Store = await owner.PostAsync("/api/stock/stores", new { branchId = branch2, name = "B2 raw", kind = "Raw" });
        Assert.Equal(201, b2Store.Status);
        var b2Raw = Id(b2Store.Body);

        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        async Task<(Guid Id, Guid Base)> Product(string sku, string name, string type, string unit, decimal reorder)
        {
            var r = await owner.PostAsync("/api/products", new { sku, name, type, baseUnitId = units[unit], reorderLevel = reorder, units = Array.Empty<object>() });
            Assert.True(r.Status == 201, r.Body.ToString());
            return (Id(r.Body), Id(r.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == unit)));
        }
        var rod = await Product("ROD-12", "Brass rod 12 mm", "Raw", "KG", 200m);
        var washer = await Product("WSH-1", "Washer", "Consumable", "KG", 50m);   // never stocked: out of stock

        async Task Opening(Guid store, decimal qty)
        {
            var r = await owner.PostAsync("/api/stock/documents/opening", new
            {
                storeId = store, date = Today, lines = new[] { new { productId = rod.Id, productUnitId = rod.Base, qty, rate = 1000m } },
            });
            Assert.True(r.Status == 201, r.Body.ToString());
        }
        await Opening(raw, 100m);      // head office 100,000
        await Opening(b2Raw, 300m);    // branch 2 300,000

        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Lahore Metals", creditDays = 30 } })).Body);
        var purchase = await owner.PostAsync("/api/purchasing/purchases?post=true", new
        {
            vendorPartyId = vendor, storeId = raw, date = Today, discount = 0m, freight = 0m, otherCharges = 0m, landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = rod.Id, productUnitId = rod.Base, qty = 50m, rate = 2000m } },
        });
        Assert.True(purchase.Status == 201, purchase.Body.ToString());

        // Owner: every branch and store.
        var stock = (await owner.GetAsync("/api/stock/dashboard")).Body;
        Assert.Equal((500000m, 500000m, 0m), (Dec(stock, "totalValue"), Dec(stock, "valueIn"), Dec(stock, "valueOut")));
        var byStore = stock.GetProperty("stores").EnumerateArray().ToDictionary(s => s.GetProperty("storeId").GetGuid(), s => Dec(s, "value"));
        Assert.Equal((200000m, 300000m), (byStore[raw], byStore[b2Raw]));
        Assert.Equal((1, 1), (stock.GetProperty("lowCount").GetInt32(), stock.GetProperty("outCount").GetInt32()));   // rod 450 > 200; washer none
        Assert.Equal("WSH-1", stock.GetProperty("low")[0].GetProperty("sku").GetString());
        var flows = stock.GetProperty("flows").EnumerateArray().ToDictionary(f => f.GetProperty("docType").GetString()!, f => Dec(f, "valueIn"));
        Assert.Equal((400000m, 100000m), (flows["OPENING"], flows["GRN"]));

        // One store: rod 150 KG there is under 200; the washer was never in that store, so it is not listed.
        var one = (await owner.GetAsync($"/api/stock/dashboard?storeId={raw}")).Body;
        Assert.Equal((200000m, 1, 0), (Dec(one, "totalValue"), one.GetProperty("lowCount").GetInt32(), one.GetProperty("outCount").GetInt32()));
        Assert.Equal("ROD-12", one.GetProperty("low")[0].GetProperty("sku").GetString());

        var buying = (await owner.GetAsync("/api/purchasing/dashboard")).Body;
        Assert.Equal((100000m, 1, 100000m, 0m), (Dec(buying, "total"), buying.GetProperty("count").GetInt32(), Dec(buying, "payable"), Dec(buying, "overdue")));
        var buyingBranches = buying.GetProperty("branches").EnumerateArray().ToDictionary(b => b.GetProperty("branchId").GetGuid(), b => Dec(b, "total"));
        Assert.Equal((2, 0m), (buyingBranches.Count, buyingBranches[branch2]));
        Assert.Equal("Lahore Metals", buying.GetProperty("topVendors")[0].GetProperty("name").GetString());

        var money = (await owner.GetAsync($"/api/accounts/reports/dashboard?from={Today[..8]}01&to={Today}")).Body;
        Assert.Equal(2, money.GetProperty("branches").GetArrayLength());
        Assert.Equal(Today, money.GetProperty("periodTo").GetString());
        Assert.Equal(400, (await owner.GetAsync($"/api/accounts/reports/dashboard?from={Today}&to=2000-01-01")).Status);

        // A branch user (read-only, branch 2 only): their branch's stores and purchases, nothing of the head office.
        var manager = await data.MemberWithRoleAsync(t.A.Id, SystemRoles.Viewer);
        Assert.True((await owner.PutAsync($"/api/users/{manager.Id}/branches", new { branchIds = new[] { branch2 } })).Status is 200 or 204);
        var client = await LoginAsync(manager.Email!);
        var theirs = (await client.GetAsync("/api/stock/dashboard")).Body;
        Assert.Equal((300000m, 300000m), (Dec(theirs, "totalValue"), Dec(theirs, "valueIn")));
        Assert.Equal([b2Raw], theirs.GetProperty("stores").EnumerateArray().Select(s => s.GetProperty("storeId").GetGuid()).ToArray());
        Assert.Equal(404, (await client.GetAsync($"/api/stock/dashboard?storeId={raw}")).Status);
        var theirBuying = (await client.GetAsync("/api/purchasing/dashboard")).Body;
        Assert.Equal((0m, 0m), (Dec(theirBuying, "total"), Dec(theirBuying, "payable")));
        Assert.Equal([branch2], theirBuying.GetProperty("branches").EnumerateArray().Select(b => b.GetProperty("branchId").GetGuid()).ToArray());
        Assert.Empty(theirBuying.GetProperty("topVendors").EnumerateArray());
        Assert.Equal(1, (await client.GetAsync("/api/accounts/reports/dashboard")).Body.GetProperty("branches").GetArrayLength());

        // Another tenant sees none of it, and the module switches still guard each part.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Stock);
        var other = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(0m, Dec((await other.GetAsync("/api/stock/dashboard")).Body, "totalValue"));
        Assert.Equal(404, (await other.GetAsync($"/api/stock/dashboard?storeId={raw}")).Status);
        Assert.Equal(403, (await other.GetAsync("/api/purchasing/dashboard")).Status);
    }
}
