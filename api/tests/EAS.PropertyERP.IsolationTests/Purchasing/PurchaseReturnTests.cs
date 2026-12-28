using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Purchasing;

/// <summary>Module 08 — purchase return: goods back out of their own batch at cost, the vendor debited, the price difference booked.</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchaseReturnTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Purchasing: return 30 of 100 KG; no more than is left; the purchase stays locked; unpost and cancel bring the stock back")]
    public async Task ReturnToVendor()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var raw = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Raw store"));
        var kg = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG"));
        var product = await owner.PostAsync("/api/products", new { sku = "RET-ROD", name = "Return rod", type = "Raw", baseUnitId = kg, units = Array.Empty<object>() });
        var (rod, rodKg) = (Id(product.Body), Id(product.Body.GetProperty("units")[0]));
        var vendorRes = await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Return Metals" } });
        var (vendor, vendorAccount) = (Id(vendorRes.Body), vendorRes.Body.GetProperty("ledgerAccountId").GetGuid());

        // 100 KG at 1,000 with 1,000 freight: the batch costs 1,010 a KG.
        var purchase = await owner.PostAsync("/api/purchasing/purchases?post=true", new
        {
            kind = "Direct", vendorPartyId = vendor, storeId = raw, date = Today, discount = 0m, freight = 1000m, otherCharges = 0m, landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = rod, productUnitId = rodKg, qty = 100m, rate = 1000m } },
        });
        Assert.True(purchase.Status == 201, purchase.Body.ToString());
        var (purchaseId, purchaseTotal) = (Id(purchase.Body), Dec(purchase.Body, "total"));
        var line = Id(purchase.Body.GetProperty("lines")[0]);
        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray()
            .ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        async Task<decimal> Closing(Guid account) => Dec((await owner.GetAsync($"/api/accounts/ledger/{account}?from={Today}&to={Today}")).Body, "closing");
        async Task<decimal> Qty() => (await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body.EnumerateArray().Sum(b => Dec(b, "qty"));
        var owedBefore = await Closing(vendorAccount);
        Assert.Equal(purchaseTotal, Math.Abs(owedBefore));

        var last = (await owner.GetAsync($"/api/purchasing/purchases/last-rates?vendorId={vendor}&productId={rod}")).Body.EnumerateArray().Single();
        Assert.Equal((1000m, rodKg), (Dec(last, "rate"), last.GetProperty("productUnitId").GetGuid()));

        var offered = (await owner.GetAsync($"/api/purchasing/purchases/returnable?vendorId={vendor}")).Body.EnumerateArray().Single();
        Assert.Equal((purchaseId, 0m), (offered.GetProperty("purchaseId").GetGuid(), Dec(offered, "returned")));

        object Return(decimal qty) => new
        {
            kind = "Return", vendorPartyId = vendor, storeId = raw, date = Today, vendorBillNo = "DN-7", discount = 0m, freight = 0m, otherCharges = 0m,
            landedBasis = "Value", paidAmount = 0m, gatePassNo = "GP-1", driverName = "Aslam", transporter = "City Goods",
            lines = new[] { new { productId = Guid.Empty, productUnitId = Guid.Empty, qty, rate = 1000m, returnOfLineId = line } },
        };
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases", Return(101m))).Code);   // more than was bought

        // Return 30 KG at 1,000: stock 70, the vendor debited the return's total, 300 below cost to price differences.
        var ret = await owner.PostAsync("/api/purchasing/purchases?post=true", Return(30m));
        Assert.True(ret.Status == 201, ret.Body.ToString());
        var retId = Id(ret.Body);
        var retNo = ret.Body.GetProperty("purchaseNo").GetString();
        Assert.StartsWith("PRT-", retNo);
        Assert.StartsWith("PRV-", ret.Body.GetProperty("voucherNo").GetString());
        Assert.Equal(("GP-1", "Aslam", "City Goods"), (ret.Body.GetProperty("gatePassNo").GetString(), ret.Body.GetProperty("driverName").GetString(),
            ret.Body.GetProperty("transporter").GetString()));
        var (retTotal, retTax) = (Dec(ret.Body, "total"), Dec(ret.Body, "taxTotal"));
        Assert.Equal(30000m, retTotal - retTax);
        Assert.Equal(70m, await Qty());
        Assert.Equal(Math.Abs(owedBefore) - retTotal, Math.Abs(await Closing(vendorAccount)));
        Assert.Equal(300m, Math.Abs(await Closing(mappings["PURCHASE_PRICE_DIFF"])));

        // Only 70 is left to send back; the purchase cannot be cancelled while the return stands.
        Assert.Equal(30m, Dec((await owner.GetAsync($"/api/purchasing/purchases/returnable?vendorId={vendor}")).Body[0], "returned"));
        Assert.Equal("purchase_invalid", (await owner.PostAsync("/api/purchasing/purchases", Return(71m))).Code);
        Assert.False((await owner.GetAsync($"/api/purchasing/purchases/{purchaseId}")).Body.GetProperty("canCancel").GetBoolean());
        Assert.Equal(409, (await owner.PostAsync($"/api/purchasing/purchases/{purchaseId}/cancel", new { date = Today, reason = "Wrong" })).Status);

        // Unpost: stock and vendor back; posted again with the same number.
        Assert.Equal(200, (await owner.PostAsync($"/api/purchasing/purchases/{retId}/unpost", new { })).Status);
        Assert.Equal((100m, Math.Abs(owedBefore)), (await Qty(), Math.Abs(await Closing(vendorAccount))));
        var again = await owner.PostAsync($"/api/purchasing/purchases/{retId}/post", new { });
        Assert.True(again.Status == 200, again.Body.ToString());
        Assert.Equal((retNo, 70m), (again.Body.GetProperty("purchaseNo").GetString(), await Qty()));

        // Cancel: the 30 KG come back into the same batch and the debit note is reversed.
        var cancel = await owner.PostAsync($"/api/purchasing/purchases/{retId}/cancel", new { date = Today, reason = "Vendor refused it" });
        Assert.True(cancel.Status == 200, cancel.Body.ToString());
        var batches = (await owner.GetAsync($"/api/stock/products/{rod}/batches")).Body;
        Assert.Equal((1, 100m), (batches.GetArrayLength(), Dec(batches[0], "qty")));
        Assert.Equal((Math.Abs(owedBefore), 0m), (Math.Abs(await Closing(vendorAccount)), await Closing(mappings["PURCHASE_PRICE_DIFF"])));
    }
}
