using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Item master gaps against eas-accounts: service items, FEFO and expired batches, the expiry report, locked fields.</summary>
[Collection(ApiCollection.Name)]
public sealed class ItemMasterGapsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd");

    private async Task<(AuthClient Owner, Guid Pcs, Guid Store)> SetupAsync()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);
        var pcs = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs"));
        var store = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First(s => s.GetProperty("name").GetString() == "Finished store"));
        return (owner, pcs, store);
    }

    private static async Task<(Guid Product, Guid Unit)> ProductAsync(AuthClient owner, Guid pcs, string sku, string type = "Finished", string? brand = null)
    {
        var p = await owner.PostAsync("/api/products", new { sku, name = sku, type, baseUnitId = pcs, brand });
        Assert.True(p.Status == 201, p.Body.ToString());
        return (Id(p.Body), Id(p.Body.GetProperty("units")[0]));
    }

    [Fact(DisplayName = "Service item: no stock in, sold without stock at no cost")]
    public async Task ServiceItem()
    {
        var (owner, pcs, store) = await SetupAsync();
        var (svc, unit) = await ProductAsync(owner, pcs, "SVC-POLISH", "Service");
        var opening = await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = store, date = Day(Today), lines = new[] { new { productId = svc, productUnitId = unit, qty = 1m, rate = 1m } },
        });
        Assert.Equal(400, opening.Status);
        Assert.Contains("service", opening.Body.ToString());

        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Service Traders" } })).Body);
        var sale = await owner.PostAsync("/api/sales/invoices?post=true", new
        {
            customerPartyId = customer, storeId = store, date = Day(Today), priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = svc, productUnitId = unit, qty = 3m, rate = 500m } },
        });
        Assert.True(sale.Status is 200 or 201, sale.Body.ToString());
        Assert.Equal((1500m, 0m), (sale.Body.GetProperty("total").GetDecimal(), sale.Body.GetProperty("costTotal").GetDecimal()));
    }

    [Fact(DisplayName = "Batch expiry: FEFO takes the nearest expiry first; expired held back (blocked) or last (warn); expiry report")]
    public async Task FefoExpiredAndReport()
    {
        var (owner, pcs, store) = await SetupAsync();
        var (pid, unit) = await ProductAsync(owner, pcs, "FEFO-1");
        object Line(string batchNo, DateOnly expiry) => new { productId = pid, productUnitId = unit, qty = 10m, rate = 5m, batchNo, expiry = Day(expiry) };
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = store, date = Day(Today.AddDays(-60)), lines = new[] { Line("FAR", Today.AddDays(200)), Line("OLD-GONE", Today.AddDays(-1)) },
        })).Status);
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = store, date = Day(Today.AddDays(-5)), lines = new[] { Line("SOON", Today.AddDays(10)) },
        })).Status);

        async Task<JsonElement> Pick(decimal qty) => (await owner.GetAsync($"/api/stock/pick?storeId={store}&productId={pid}&qty={qty}")).Body;
        var first = await Pick(5);
        Assert.Equal("SOON", first.GetProperty("parts")[0].GetProperty("batchNo").GetString());   // FIFO would take FAR (received first)
        var tooMuch = await Pick(25);
        Assert.Contains("expired", tooMuch.GetProperty("shortage").GetString());               // 20 usable, 10 expired held back

        var rules = new { variantsEnabled = true, itemImageEnabled = true, alternateBarcodeEnabled = true, batchExpiryEnabled = true, expiryRequired = false };
        Assert.Equal(200, (await owner.PutAsync("/api/products/settings", new { rules.variantsEnabled, rules.itemImageEnabled, rules.alternateBarcodeEnabled, rules.batchExpiryEnabled, rules.expiryRequired, autoSelectNearestExpiry = true, blockExpiredBatches = false, nearExpiryDays = 15 })).Status);
        var warn = await Pick(25);
        Assert.Equal(JsonValueKind.Null, warn.GetProperty("shortage").ValueKind);
        Assert.Equal(["SOON", "FAR", "OLD-GONE"], warn.GetProperty("parts").EnumerateArray().Select(p => p.GetProperty("batchNo").GetString()));

        var report = (await owner.GetAsync($"/api/stock/expiry?storeId={store}")).Body.EnumerateArray()
            .Where(r => r.GetProperty("productId").GetGuid() == pid).ToDictionary(r => r.GetProperty("batchNo").GetString()!, r => r.GetProperty("status").GetString());
        Assert.Equal(("Expired", "Near", "Ok"), (report["OLD-GONE"], report["SOON"], report["FAR"]));
        Assert.Equal(400, (await owner.PutAsync("/api/products/settings", new { rules.variantsEnabled, rules.itemImageEnabled, rules.alternateBarcodeEnabled, rules.batchExpiryEnabled, rules.expiryRequired, nearExpiryDays = 0 })).Status);
    }

    [Fact(DisplayName = "Service item cannot be a BOM material")]
    public async Task ServiceNotMaterial()
    {
        var (owner, pcs, _) = await SetupAsync();
        var (svc, svcUnit) = await ProductAsync(owner, pcs, "SVC-PLATE", "Service");
        var (made, _) = await ProductAsync(owner, pcs, "MADE-1");
        var bom = await owner.PostAsync($"/api/products/{made}/boms", new
        {
            outputQty = 1m, lines = new[] { new { componentId = svc, productUnitId = svcUnit, qty = 1m, scrapProductId = (Guid?)null, scrapQty = (decimal?)null } },
            labour = Array.Empty<object>(), overheads = Array.Empty<object>(),
        });
        Assert.Equal(400, bom.Status);
        Assert.Contains("service", bom.Body.ToString());
    }

    [Fact(DisplayName = "Bell: one batch expiry alert a day for a stock user when batches are expired or near")]
    public async Task ExpiryAlert()
    {
        var (owner, pcs, store) = await SetupAsync();
        static int Alerts(ApiResult r) => r.Body.GetProperty("items").EnumerateArray().Count(n => n.GetProperty("action").GetString() == "stock.expiry-alert");
        Assert.Equal(0, Alerts(await owner.GetAsync("/api/notifications")));   // nothing near yet

        var (pid, unit) = await ProductAsync(owner, pcs, "ALERT-1");
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = store, date = Day(Today), lines = new[] { new { productId = pid, productUnitId = unit, qty = 5m, rate = 5m, batchNo = "A-NEAR", expiry = Day(Today.AddDays(3)) } },
        })).Status);
        Assert.Equal(200, (await owner.GetAsync("/api/notifications/unread-count")).Status);
        var list = await owner.GetAsync("/api/notifications");
        Assert.Equal(1, Alerts(list));                                          // made once, not again on the next load
        var alert = list.Body.GetProperty("items").EnumerateArray().First(n => n.GetProperty("action").GetString() == "stock.expiry-alert");
        Assert.Equal("/app/stock/expiry", alert.GetProperty("link").GetString());
        Assert.Contains("1 expiring within 30 days", alert.GetProperty("title").GetString());
    }

    [Fact(DisplayName = "Form designer lock: a saved product keeps a locked field; other fields still change")]
    public async Task LockedField()
    {
        var (owner, pcs, _) = await SetupAsync();
        var (pid, _) = await ProductAsync(owner, pcs, "LOCK-1", brand: "Sonex");
        Assert.Equal(200, (await owner.PutAsync("/api/form-design/product", new { fields = new[] { new { fieldKey = "brand", caption = "Make", isVisible = true, isRequired = false, isReadOnly = true, sortOrder = (int?)null } } })).Status);

        object Body(string brand, string notes) => new { sku = "LOCK-1", name = "LOCK-1", type = "Finished", baseUnitId = pcs, brand, notes };
        var changed = await owner.PutAsync($"/api/products/{pid}", Body("Other", "x"));
        Assert.Equal(400, changed.Status);
        Assert.Contains("Make", changed.Body.ToString());
        Assert.Equal(200, (await owner.PutAsync($"/api/products/{pid}", Body("Sonex", "new notes"))).Status);
    }
}
