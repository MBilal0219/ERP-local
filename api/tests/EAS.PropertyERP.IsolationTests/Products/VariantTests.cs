using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06, variants under one product, step 1: attribute masters and every product's default variant.</summary>
[Collection(ApiCollection.Name)]
public sealed class VariantTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Attributes = "/api/products/variant-attributes";

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static string[] Codes(JsonElement attribute) =>
        attribute.GetProperty("values").EnumerateArray().Select(v => v.GetProperty("code").GetString()!).ToArray();

    [Fact(DisplayName = "Variant attributes: values with codes made from them, no duplicates, rename keeps ids; tenants see only their own")]
    public async Task AttributeMasters()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var colour = await owner.PostAsync(Attributes, new { name = "Colour", values = new[] { new { value = "Red" }, new { value = "Light blue" } } });
        Assert.Equal(201, colour.Status);
        Assert.Equal(["RED", "LIGHTBLUE"], Codes(colour.Body));
        var size = await owner.PostAsync(Attributes, new { name = "Size", values = new object[] { new { value = "1/2\"" }, new { value = "3/4\"", code = "34" } } });
        Assert.Equal(["12", "34"], Codes(size.Body));

        Assert.Equal(400, (await owner.PostAsync(Attributes, new { name = "colour" })).Status);                                        // name taken
        Assert.Equal(400, (await owner.PostAsync(Attributes, new { name = "Finish", values = new[] { new { value = "Chrome" }, new { value = "chrome" } } })).Status);
        Assert.Equal(400, (await owner.PostAsync(Attributes, new { name = "Finish", values = new[] { new { value = "Matt", code = "M-1" } } })).Status);

        // Rename a value and swap codes: the values keep their ids.
        var red = colour.Body.GetProperty("values")[0];
        var blue = colour.Body.GetProperty("values")[1];
        var updated = await owner.PutAsync($"{Attributes}/{Id(colour.Body)}", new
        {
            name = "Colour",
            values = new object[]
            {
                new { id = Id(red), value = "Red", code = "LIGHTBLUE" },
                new { id = Id(blue), value = "Sky blue", code = "RED" },
                new { value = "Black" },
            },
        });
        Assert.Equal(200, updated.Status);
        var values = updated.Body.GetProperty("values").EnumerateArray().ToList();
        Assert.Equal((Id(red), "LIGHTBLUE"), (Id(values[0]), values[0].GetProperty("code").GetString()));
        Assert.Equal((Id(blue), "Sky blue"), (Id(values[1]), values[1].GetProperty("value").GetString()));
        Assert.Equal("BLACK", values[2].GetProperty("code").GetString());

        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(0, (await ownerB.GetAsync(Attributes)).Body.GetArrayLength());
        Assert.Equal(404, (await ownerB.DeleteAsync($"{Attributes}/{Id(size.Body)}")).Status);

        Assert.Equal(204, (await owner.DeleteAsync($"{Attributes}/{Id(size.Body)}")).Status);
        Assert.Single((await owner.GetAsync(Attributes)).Body.EnumerateArray());
    }

    [Fact(DisplayName = "Default variant: every product has one with its SKU; stock rows point at it; a variant of another product is refused")]
    public async Task DefaultVariant()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Stock);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var store = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().First(s => s.GetProperty("name").GetString() == "Raw store");

        async Task<JsonElement> Product(string sku, string name)
        {
            var r = await owner.PostAsync("/api/products", new { sku, name, type = "Raw", baseUnitId = units["KG"], units = Array.Empty<object>() });
            Assert.Equal(201, r.Status);
            return r.Body;
        }
        var rod = await Product("ROD-12", "Brass rod 12 mm");
        var other = await Product("ROD-16", "Brass rod 16 mm");
        var variant = rod.GetProperty("variants").EnumerateArray().Single();
        Assert.Equal(("ROD-12", true, 0), (variant.GetProperty("sku").GetString(), variant.GetProperty("isDefault").GetBoolean(),
            variant.GetProperty("values").GetArrayLength()));

        // The default variant follows the product's SKU.
        var renamed = await owner.PutAsync($"/api/products/{Id(rod)}", new { sku = "ROD-12-H", name = "Brass rod 12 mm", type = "Raw", baseUnitId = units["KG"], units = Array.Empty<object>() });
        Assert.Equal(200, renamed.Status);
        var after = renamed.Body.GetProperty("variants").EnumerateArray().Single();
        Assert.Equal((Id(variant), "ROD-12-H"), (Id(after), after.GetProperty("sku").GetString()));

        var kg = Id(rod.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "KG"));
        var opening = await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = Id(store), date = Today, lines = new[] { new { productId = Id(rod), productUnitId = kg, qty = 40m, rate = 1950m } },
        });
        Assert.Equal(201, opening.Status);

        var pick = await owner.GetAsync($"/api/stock/pick?storeId={Id(store)}&productId={Id(rod)}&variantId={Id(variant)}&qty=10");
        Assert.Equal((200, 40m), (pick.Status, pick.Body.GetProperty("available").GetDecimal()));
        Assert.Equal(40m, (await owner.GetAsync($"/api/stock/pick?storeId={Id(store)}&productId={Id(rod)}&qty=10")).Body.GetProperty("available").GetDecimal());
        var otherVariant = Id(other.GetProperty("variants")[0]);
        Assert.Equal(400, (await owner.GetAsync($"/api/stock/pick?storeId={Id(store)}&productId={Id(rod)}&variantId={otherVariant}&qty=10")).Status);
    }
}
