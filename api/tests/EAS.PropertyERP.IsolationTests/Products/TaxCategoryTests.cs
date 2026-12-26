using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Tax category on the item master: zero-rated and exempt keep no tax rate; standard keeps its own.</summary>
[Collection(ApiCollection.Name)]
public sealed class TaxCategoryTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    [Fact(DisplayName = "Tax category: standard keeps its rate, zero-rated and exempt are 0%")]
    public async Task Categories()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);
        var kg = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().First(x => x.GetProperty("code").GetString() == "KG").GetProperty("id").GetGuid();

        async Task<JsonElement> Create(string sku, string category) =>
            (await owner.PostAsync("/api/products", new { sku, name = sku, type = "Raw", baseUnitId = kg, taxPercent = 5m, taxCategory = category, units = Array.Empty<object>() })).Body;
        var standard = await Create("TC-1", "Standard");
        var zero = await Create("TC-2", "ZeroRated");
        var exempt = await Create("TC-3", "Exempt");
        Assert.Equal(("Standard", 5m), (standard.GetProperty("taxCategory").GetString(), standard.GetProperty("taxPercent").GetDecimal()));
        Assert.Equal(("ZeroRated", 0m), (zero.GetProperty("taxCategory").GetString(), zero.GetProperty("taxPercent").GetDecimal()));
        Assert.Equal(("Exempt", 0m), (exempt.GetProperty("taxCategory").GetString(), exempt.GetProperty("taxPercent").GetDecimal()));
    }
}
