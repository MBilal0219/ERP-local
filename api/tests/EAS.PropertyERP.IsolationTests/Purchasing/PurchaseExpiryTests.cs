using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Purchasing;

/// <summary>Purchase lots carry their expiry and manufacturing date to the batch; required expiry is checked (Inventory control).</summary>
[Collection(ApiCollection.Name)]
public sealed class PurchaseExpiryTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private static readonly string Today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static Guid Id(JsonElement x) => x.GetProperty("id").GetGuid();

    [Fact(DisplayName = "Purchase expiry: dates saved and posted to the batch; required for batch-tracked items; mfg after expiry refused")]
    public async Task LotDates()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Purchasing);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var store = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First());
        var kg = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().First(x => x.GetProperty("code").GetString() == "KG"));
        var product = await owner.PostAsync("/api/products", new { sku = "PX-1", name = "Flux paste", type = "Raw", baseUnitId = kg, isBatchTracked = true, units = Array.Empty<object>() });
        Assert.Equal(201, product.Status);
        var pid = Id(product.Body);
        var unit = Id(product.Body.GetProperty("units").EnumerateArray().Single());
        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Paste Co", creditDays = 0 } })).Body);
        Assert.Equal(200, (await owner.PutAsync("/api/products/settings", new { variantsEnabled = true, itemImageEnabled = true, alternateBarcodeEnabled = true, batchExpiryEnabled = true, expiryRequired = true })).Status);

        Task<ApiResult> Purchase(string? expiry, string? mfgDate) => owner.PostAsync("/api/purchasing/purchases?post=true", new
        {
            vendorPartyId = vendor, storeId = store, date = Today, discount = 0m, freight = 0m, otherCharges = 0m, landedBasis = "Value", paidAmount = 0m,
            lines = new[] { new { productId = pid, productUnitId = unit, qty = 10m, rate = 50m, expiry, mfgDate } },
        });
        Assert.Equal(400, (await Purchase(null, null)).Status);                       // required
        Assert.Equal(400, (await Purchase("2027-01-01", "2027-02-01")).Status);       // mfg after expiry
        var ok = await Purchase("2027-06-30", "2026-12-01");
        Assert.True(ok.Status == 201, ok.Body.ToString());
        var line = (await owner.GetAsync($"/api/purchasing/purchases/{Id(ok.Body)}")).Body.GetProperty("lines")[0];
        Assert.Equal(("2027-06-30", "2026-12-01"), (line.GetProperty("expiry").GetString(), line.GetProperty("mfgDate").GetString()));
        var batches = (await owner.GetAsync($"/api/stock/products/{pid}/batches")).Body.ToString();
        Assert.Contains("2027-06-30", batches);
    }
}
