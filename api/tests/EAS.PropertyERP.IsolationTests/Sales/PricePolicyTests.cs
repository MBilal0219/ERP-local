using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Sales;

/// <summary>Customer price policy: dated versions, the version in force by invoice date, fixed rates enforced on the sale.</summary>
[Collection(ApiCollection.Name)]
public sealed class PricePolicyTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Price policy: versions by date, lookup picks the one in force, a fixed rate blocks another rate on the invoice")]
    public async Task VersionsLookupAndFixedRate()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var pcs = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs"));
        var p = (await owner.PostAsync("/api/products", new { sku = "PP-1", name = "PP-1", type = "Finished", baseUnitId = pcs })).Body;
        var (product, unit) = (Id(p), Id(p.GetProperty("units")[0]));
        var fg = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First(s => s.GetProperty("name").GetString() == "Finished store");
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = Id(fg), date = Day(Today.AddDays(-30)),
            lines = new[] { new { productId = product, productUnitId = unit, qty = 100m, rate = 50m } },
        })).Status);
        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Policy Traders" } })).Body);
        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Policy Metals" } })).Body);

        object Version(DateOnly from, decimal rate) => new { partyId = customer, effectiveDate = Day(from), rates = new[] { new { productId = product, rate } } };
        var v1 = await owner.PostAsync("/api/sales/price-policy", Version(Today.AddDays(-20), 90m));
        Assert.True(v1.Status == 201, v1.Body.ToString());
        Assert.Equal(1, v1.Body.GetProperty("versionNo").GetInt32());
        var v2 = await owner.PostAsync("/api/sales/price-policy", Version(Today.AddDays(-5), 95m));
        Assert.Equal(2, v2.Body.GetProperty("versionNo").GetInt32());
        Assert.Equal(409, (await owner.PostAsync("/api/sales/price-policy", Version(Today.AddDays(-5), 99m))).Status);
        Assert.Equal(400, (await owner.PostAsync("/api/sales/price-policy", new { partyId = vendor, effectiveDate = Day(Today), rates = new[] { new { productId = product, rate = 1m } } })).Status);
        Assert.Equal(2, (await owner.GetAsync($"/api/sales/price-policy?partyId={customer}")).Body.GetArrayLength());

        async Task<JsonElement> Lookup(DateOnly d) => (await owner.GetAsync($"/api/sales/price-policy/lookup?partyId={customer}&date={Day(d)}")).Body;
        Assert.Equal(JsonValueKind.Null, (await Lookup(Today.AddDays(-25))).GetProperty("versionNo").ValueKind);
        Assert.Equal(90m, (await Lookup(Today.AddDays(-10))).GetProperty("rates").GetProperty(product.ToString()).GetDecimal());
        var now = await Lookup(Today);
        Assert.Equal((2, 95m, true), (now.GetProperty("versionNo").GetInt32(), now.GetProperty("rates").GetProperty(product.ToString()).GetDecimal(), now.GetProperty("allowManualRate").GetBoolean()));

        object Sale(decimal rate) => new
        {
            customerPartyId = customer, storeId = Id(fg), date = Day(Today), priceList = "Wholesale", discount = 0m, freight = 0m, receivedAmount = 0m,
            lines = new[] { new { productId = product, productUnitId = unit, qty = 2m, rate } },
        };
        Assert.Equal(200, (await owner.PostAsync("/api/sales/invoices/preview", Sale(80m))).Status);   // manual rate allowed by default

        Assert.Equal(200, (await owner.PutAsync("/api/sales/settings", new { creditLimit = "Warn", belowCost = "Warn", defaultPriceList = "Wholesale", policyAllowManualRate = false })).Status);
        var blocked = await owner.PostAsync("/api/sales/invoices/preview", Sale(80m));
        Assert.Equal(400, blocked.Status);
        Assert.Contains("price policy", blocked.Body.ToString());
        Assert.Equal(200, (await owner.PostAsync("/api/sales/invoices/preview", Sale(95m))).Status);

        // Update replaces the rates; delete removes the version and the older one is in force again.
        Assert.Equal(200, (await owner.PutAsync($"/api/sales/price-policy/{Id(v2.Body)}", Version(Today.AddDays(-5), 97m))).Status);
        Assert.Equal(97m, (await Lookup(Today)).GetProperty("rates").GetProperty(product.ToString()).GetDecimal());
        Assert.Equal(204, (await owner.DeleteAsync($"/api/sales/price-policy/{Id(v2.Body)}")).Status);
        Assert.Equal(1, (await Lookup(Today)).GetProperty("versionNo").GetInt32());
    }
}
