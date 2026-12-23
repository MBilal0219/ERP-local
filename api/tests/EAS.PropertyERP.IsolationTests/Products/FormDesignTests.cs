using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>The Form Designer: field settings of a form, and the item master's required fields checked by the server.</summary>
[Collection(ApiCollection.Name)]
public sealed class FormDesignTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/form-design/product";

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static object F(string fieldKey, string? caption = null, bool isVisible = true, bool isRequired = false, bool isReadOnly = false, int? sortOrder = null) =>
        new { fieldKey, caption, isVisible, isRequired, isReadOnly, sortOrder };

    [Fact(DisplayName = "Form design: saved per form, as-built fields not stored, required checked on products; tenants apart")]
    public async Task Design()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(0, (await owner.GetAsync(Url)).Body.GetArrayLength());

        var saved = await owner.PutAsync(Url, new { fields = new[] { F("brand", "Make", isRequired: true), F("hsCode", isVisible: false), F("notes") } });
        Assert.Equal(200, saved.Status);
        var rows = saved.Body.EnumerateArray().ToDictionary(x => x.GetProperty("fieldKey").GetString()!);
        Assert.Equal(["brand", "hsCode"], rows.Keys.Order());   // notes is as built: no row
        Assert.Equal("Make", rows["brand"].GetProperty("caption").GetString());

        Assert.Equal(400, (await owner.PutAsync(Url, new { fields = new[] { F("brand", isVisible: false, isRequired: true) } })).Status);   // required must show
        Assert.Equal(400, (await owner.PutAsync("/api/form-design/Bad Key!", new { fields = Array.Empty<object>() })).Status);

        var kg = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().First(x => x.GetProperty("code").GetString() == "KG").GetProperty("id").GetGuid();
        var missing = await owner.PostAsync("/api/products", new { sku = "FD-1", name = "No make", type = "Raw", baseUnitId = kg, units = Array.Empty<object>() });
        Assert.Equal(400, missing.Status);
        Assert.Contains("Make", missing.Body.ToString());
        Assert.Equal(201, (await owner.PostAsync("/api/products", new { sku = "FD-2", name = "With make", type = "Raw", baseUnitId = kg, brand = "Race", units = Array.Empty<object>() })).Status);

        var other = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(0, (await other.GetAsync(Url)).Body.GetArrayLength());
    }
}
