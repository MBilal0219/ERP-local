using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Purchasing;

/// <summary>Module 08 — weight fix: a posted line weighed again after some of it went out; the bill stays, the lot's cost follows.</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchaseWeightFixTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Purchasing: 100 KG weighed 102 after 30 went out; lot 72 at the same money; not below what went out; never to an empty lot with value")]
    public async Task Reweigh()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var raw = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Raw store"));
        var kg = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG"));
        var product = await owner.PostAsync("/api/products", new { sku = "WF-ROD", name = "Weighed rod", type = "Raw", baseUnitId = kg, units = Array.Empty<object>() });
        var (rod, rodKg) = (Id(product.Body), Id(product.Body.GetProperty("units")[0]));
        var vendorRes = await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Scale Metals" } });
        var (vendor, vendorAccount) = (Id(vendorRes.Body), vendorRes.Body.GetProperty("ledgerAccountId").GetGuid());

        // 100 KG at 1,000 + 1,000 freight: the lot is worth 101,000 (1,010 a KG).
        var purchase = await owner.PostAsync("/api/purchasing/purchases?post=true", new
        {
            kind = "Direct", vendorPartyId = vendor, storeId = raw, date = Today, discount = 0m, freight = 1000m, otherCharges = 0m, landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = rod, productUnitId = rodKg, qty = 100m, rate = 1000m } },
        });
        Assert.True(purchase.Status == 201, purchase.Body.ToString());
        var id = Id(purchase.Body);
        var line = Id(purchase.Body.GetProperty("lines")[0]);
        async Task<decimal> Closing(Guid account) => Dec((await owner.GetAsync($"/api/accounts/ledger/{account}?from={Today}&to={Today}")).Body, "closing");
        async Task<(decimal Qty, decimal Value)> Lot()
        {
            var b = (await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body.EnumerateArray().ToList();
            return (b.Sum(x => Dec(x, "qty")), b.Sum(x => Dec(x, "value")));
        }
        var owed = await Closing(vendorAccount);

        // 30 KG go out (a return at cost): 70 KG worth 70,700 are left.
        var ret = await owner.PostAsync("/api/purchasing/purchases?post=true", new
        {
            kind = "Return", vendorPartyId = vendor, storeId = raw, date = Today, discount = 0m, freight = 0m, otherCharges = 0m, landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = Guid.Empty, productUnitId = Guid.Empty, qty = 30m, rate = 1010m, returnOfLineId = line } },
        });
        Assert.True(ret.Status == 201, ret.Body.ToString());
        Assert.Equal((70m, 70700m), await Lot());
        var vendorAfterReturn = await Closing(vendorAccount);

        // On the scale it was 102: the lot is 72 KG, still worth 70,700; the purchase and the vendor do not change.
        var fixedRes = await owner.PostAsync($"/api/purchasing/purchases/{id}/lines/{line}/reweigh", new { qty = 102m, reason = "Scale slip 4471" });
        Assert.True(fixedRes.Status == 200, fixedRes.Body.ToString());
        var l0 = fixedRes.Body.GetProperty("lines")[0];
        Assert.Equal((102m, 100m), (Dec(l0, "weighedBaseQty"), Dec(l0, "qty")));
        Assert.Equal(Math.Round(70700m / 72m, 4), Dec(l0, "unitCost"));
        Assert.Equal(Dec(purchase.Body, "total"), Dec(fixedRes.Body, "total"));
        Assert.Equal((72m, 70700m), await Lot());
        Assert.Equal(vendorAfterReturn, await Closing(vendorAccount));
        Assert.NotEqual(owed, vendorAfterReturn);   // the return did move the vendor; the weight fix did not

        // Not below what already went out (30), and never to an empty lot that still holds money.
        Assert.Equal(409, (await owner.PostAsync($"/api/purchasing/purchases/{id}/lines/{line}/reweigh", new { qty = 29m })).Status);
        Assert.Equal(409, (await owner.PostAsync($"/api/purchasing/purchases/{id}/lines/{line}/reweigh", new { qty = 30m })).Status);
        Assert.Equal("purchase_invalid", (await owner.PostAsync($"/api/purchasing/purchases/{id}/lines/{line}/reweigh", new { qty = 102m })).Code);

        // Down to 98: 68 KG left, still 70,700.
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/purchases/{id}/lines/{line}/reweigh", new { qty = 98m })).Status);
        Assert.Equal((68m, 70700m), await Lot());
    }
}
