using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 05 — inventory control: the company's item master switches, and expiry required on new batches.</summary>
[Collection(ApiCollection.Name)]
public sealed class InventorySettingsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/products/settings";
    private static readonly string Today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static Guid Id(JsonElement x) => x.GetProperty("id").GetGuid();
    private static bool B(JsonElement x, string name) => x.GetProperty(name).GetBoolean();

    [Fact(DisplayName = "Inventory control: defaults, save, required expiry on a batch-tracked opening; tenants apart")]
    public async Task Switches()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Stock);   // with Products and Accounts
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var start = (await owner.GetAsync(Url)).Body;
        Assert.Equal((true, true, true, true, false), (B(start, "variantsEnabled"), B(start, "itemImageEnabled"), B(start, "alternateBarcodeEnabled"),
            B(start, "batchExpiryEnabled"), B(start, "expiryRequired")));

        // Expiry required without the expiry field is dropped.
        var off = await owner.PutAsync(Url, new { variantsEnabled = false, itemImageEnabled = true, alternateBarcodeEnabled = false, batchExpiryEnabled = false, expiryRequired = true });
        Assert.Equal(200, off.Status);
        Assert.Equal((false, false, false), (B(off.Body, "variantsEnabled"), B(off.Body, "alternateBarcodeEnabled"), B(off.Body, "expiryRequired")));

        var on = await owner.PutAsync(Url, new { variantsEnabled = true, itemImageEnabled = true, alternateBarcodeEnabled = true, batchExpiryEnabled = true, expiryRequired = true });
        Assert.True(B(on.Body, "expiryRequired"));

        var store = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First();
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        async Task<(Guid Id, Guid Base)> Product(string sku, bool batch)
        {
            var r = await owner.PostAsync("/api/products", new { sku, name = sku, type = "Raw", baseUnitId = units["KG"], isBatchTracked = batch, units = Array.Empty<object>() });
            Assert.True(r.Status == 201, r.Body.ToString());
            return (Id(r.Body), Id(r.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG")));
        }
        Task<ApiResult> Opening((Guid Id, Guid Base) p, string? expiry) => owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = Id(store), date = Today, lines = new[] { new { productId = p.Id, productUnitId = p.Base, qty = 5m, rate = 100m, expiry } },
        });
        var tracked = await Product("EXP-1", batch: true);
        var plain = await Product("EXP-2", batch: false);
        Assert.Equal(400, (await Opening(tracked, null)).Status);
        Assert.Equal(201, (await Opening(tracked, "2027-06-30")).Status);
        Assert.Equal(201, (await Opening(plain, null)).Status);   // only batch-tracked items

        var other = await LoginAsync(t.OwnerB.Email!);
        Assert.False(B((await other.GetAsync(Url)).Body, "expiryRequired"));   // B keeps its defaults
    }
}
