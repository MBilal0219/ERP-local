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

    [Fact(DisplayName = "Variants: colour × size under one product; lines must choose one; scan by SKU; stock, sale and picker per variant; used ones are kept")]
    public async Task VariantsEndToEnd()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);   // brings Stock, Products, Accounts
        var owner = await LoginAsync(t.OwnerA.Email!);
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var fg = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Finished store"));

        var colour = (await owner.PostAsync(Attributes, new { name = "Colour", values = new[] { new { value = "Red" }, new { value = "Blue" } } })).Body;
        var size = (await owner.PostAsync(Attributes, new { name = "Size", values = new[] { new { value = "1/2\"" }, new { value = "3/4\"" } } })).Body;
        Guid V(JsonElement a, string value) => Id(a.GetProperty("values").EnumerateArray().Single(v => v.GetProperty("value").GetString() == value));
        var (red, blue, half, threeQ) = (V(colour, "Red"), V(colour, "Blue"), V(size, "1/2\""), V(size, "3/4\""));

        var mora = await owner.PostAsync("/api/products", new
        {
            sku = "MORA", name = "Mora mechanism", type = "Finished", baseUnitId = units["Pcs"], weightPerPieceG = 40m,
            units = new object[] { new { kind = "Standard", unitId = units["Pcs"], retail = 10m }, new { kind = "Standard", unitId = units["KG"] } },
        });
        Assert.True(mora.Status == 201, mora.Body.ToString());
        var moraId = Id(mora.Body);
        Guid Unit(string code) => Id(mora.Body.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == code));
        var (pcs, kg) = (Unit("Pcs"), Unit("KG"));
        var attrs = new[] { Id(colour), Id(size) };

        // Blue 3/4" does not exist; Red 3/4" weighs 80 g and sells at 25 retail.
        var saved = await owner.PutAsync($"/api/products/{moraId}/variants", new
        {
            attributeIds = attrs,
            variants = new object[]
            {
                new { valueIds = new[] { red, half } },
                new { valueIds = new[] { blue, half } },
                new { valueIds = new[] { threeQ, red }, weightPerPieceG = 80m, retailPrice = 25m },
            },
        });
        Assert.True(saved.Status == 200, saved.Body.ToString());
        var variants = saved.Body.GetProperty("variants").EnumerateArray().Where(v => !v.GetProperty("isDefault").GetBoolean())
            .ToDictionary(v => v.GetProperty("name").GetString()!, v => v);
        Assert.Equal(["Blue · 1/2\"", "Red · 1/2\"", "Red · 3/4\""], variants.Keys.Order().ToArray());
        Assert.Equal("MORA-RED-12", variants["Red · 1/2\""].GetProperty("sku").GetString());
        var (redHalf, blueHalf, redThreeQ) = (Id(variants["Red · 1/2\""]), Id(variants["Blue · 1/2\""]), Id(variants["Red · 3/4\""]));
        Assert.Equal(3, (await owner.GetAsync("/api/products?search=MORA-RED")).Body.EnumerateArray().Single().GetProperty("variantCount").GetInt32());

        // Twice the same colour and size, or a value missing, is refused.
        Assert.Equal(400, (await owner.PutAsync($"/api/products/{moraId}/variants", new
        {
            attributeIds = attrs, variants = new object[] { new { valueIds = new[] { red, half } }, new { valueIds = new[] { half, red } } },
        })).Status);
        Assert.Equal(400, (await owner.PutAsync($"/api/products/{moraId}/variants", new { attributeIds = attrs, variants = new object[] { new { valueIds = new[] { red } } } })).Status);

        // A scanned or typed SKU finds the product and its variant.
        var hit = (await owner.GetAsync("/api/products/lookup?code=mora-blue-12")).Body;
        Assert.Equal((moraId, blueHalf, "Blue · 1/2\""), (hit.GetProperty("productId").GetGuid(), hit.GetProperty("variantId").GetGuid(), hit.GetProperty("variantName").GetString()));
        Assert.Equal(404, (await owner.GetAsync("/api/products/lookup?code=NOPE")).Status);

        // The variant's own weight and price: 1 KG of Red 3/4" is 12.5 pcs at 25 = 312.5.
        var convert = (await owner.GetAsync($"/api/products/{moraId}/convert?unitId={kg}&qty=1&variantId={redThreeQ}")).Body;
        Assert.Equal((12.5m, 312.5m), (convert.GetProperty("baseQty").GetDecimal(), convert.GetProperty("retailRate").GetDecimal()));

        // A line must say which colour and size.
        async Task<ApiResult> Opening(Guid? variantId, decimal qty) => await owner.PostAsync("/api/stock/documents/opening", new
        {
            storeId = fg, date = Today, lines = new[] { new { productId = moraId, productUnitId = pcs, qty, rate = 8m, variantId } },
        });
        Assert.Equal("product_variant_required", (await Opening(null, 5m)).Code);
        Assert.Equal(201, (await Opening(redHalf, 10m)).Status);
        Assert.Equal(201, (await Opening(blueHalf, 5m)).Status);

        var mappings = (await owner.GetAsync("/api/accounts/mappings")).Body.EnumerateArray().ToDictionary(m => m.GetProperty("key").GetString()!, m => m.GetProperty("accountId").GetGuid());
        var sale = await owner.PostAsync("/api/sales/invoices?post=true", new
        {
            customerPartyId = (Guid?)null, walkInName = "Counter", storeId = fg, date = Today, priceList = "Retail", discount = 0m, freight = 0m,
            receivedAmount = 30m, receivedAccountId = mappings["CASH_DEFAULT"],
            lines = new[] { new { productId = moraId, productUnitId = pcs, qty = 3m, rate = 10m, variantId = (Guid?)redHalf } },
        });
        Assert.True(sale.Status == 201, sale.Body.ToString());
        Assert.Equal(("MORA-RED-12", "Red · 1/2\""), (sale.Body.GetProperty("lines")[0].GetProperty("variantSku").GetString(),
            sale.Body.GetProperty("lines")[0].GetProperty("variantName").GetString()));

        // Selling more Blue than there is: the Red stock does not count.
        var tooMuchBlue = await owner.PostAsync("/api/sales/invoices?post=true", new
        {
            customerPartyId = (Guid?)null, walkInName = "Counter", storeId = fg, date = Today, priceList = "Retail", discount = 0m, freight = 0m,
            receivedAmount = 60m, receivedAccountId = mappings["CASH_DEFAULT"],
            lines = new[] { new { productId = moraId, productUnitId = pcs, qty = 6m, rate = 10m, variantId = (Guid?)blueHalf } },
        });
        Assert.Equal(409, tooMuchBlue.Status);

        var picker = (await owner.GetAsync($"/api/stock/products/{moraId}/variants?storeId={fg}")).Body.EnumerateArray()
            .ToDictionary(v => v.GetProperty("sku").GetString()!, v => v.GetProperty("qty").GetDecimal());
        Assert.Equal(new Dictionary<string, decimal> { ["MORA-RED-12"] = 7m, ["MORA-BLUE-12"] = 5m, ["MORA-RED-34"] = 0m }, picker);
        var onHand = (await owner.GetAsync("/api/stock/balances")).Body.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("productId").GetGuid() == moraId);
        Assert.Equal((12m, 2), (onHand.GetProperty("qty").GetDecimal(), onHand.GetProperty("variants").GetArrayLength()));   // zero rows hidden here

        // Red 1/2" has stock: it cannot be removed or change colour, only be switched off. The unused Red 3/4" can go.
        Assert.Equal(409, (await owner.PutAsync($"/api/products/{moraId}/variants", new
        {
            attributeIds = attrs, variants = new object[] { new { id = blueHalf, valueIds = new[] { blue, half } } },
        })).Status);
        Assert.Equal(409, (await owner.PutAsync($"/api/products/{moraId}/variants", new
        {
            attributeIds = attrs,
            variants = new object[] { new { id = redHalf, valueIds = new[] { blue, threeQ } }, new { id = blueHalf, valueIds = new[] { blue, half } } },
        })).Status);
        var kept = await owner.PutAsync($"/api/products/{moraId}/variants", new
        {
            attributeIds = attrs,
            variants = new object[] { new { id = redHalf, valueIds = new[] { red, half }, isActive = false }, new { id = blueHalf, valueIds = new[] { blue, half } } },
        });
        Assert.True(kept.Status == 200, kept.Body.ToString());
        Assert.Equal(3, kept.Body.GetProperty("variants").GetArrayLength());   // default + Red 1/2" (off) + Blue 1/2"
        Assert.Equal(409, (await owner.DeleteAsync($"{Attributes}/{Id(colour)}")).Status);   // products use Colour
    }

    [Fact(DisplayName = "Combine: one product per colour becomes one product with variants; stock, documents and SKUs move")]
    public async Task CombineFamily()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Sales);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var units = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);
        var fg = Id((await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Finished store"));
        var colour = (await owner.PostAsync(Attributes, new { name = "Colour", values = new[] { new { value = "Red" }, new { value = "Blue" }, new { value = "Gold" } } })).Body;
        Guid V(string value) => Id(colour.GetProperty("values").EnumerateArray().Single(v => v.GetProperty("value").GetString() == value));

        // The old way: one product per colour, each with stock.
        async Task<JsonElement> Product(string sku, string name, decimal retail, object[]? extra = null)
        {
            var r = await owner.PostAsync("/api/products", new
            {
                sku, name, type = "Finished", baseUnitId = units["Pcs"],
                units = new object[] { new { kind = "Standard", unitId = units["Pcs"], retail } }.Concat(extra ?? []).ToArray(),
            });
            Assert.True(r.Status == 201, r.Body.ToString());
            return r.Body;
        }
        Guid UnitOf(JsonElement p, string code) => Id(p.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == code));
        var red = await Product("TAP-RED", "Tap red", 100m);
        var blue = await Product("TAP-BLUE", "Tap blue", 110m);
        var gold = await Product("TAP-GOLD", "Tap gold", 100m, [new { kind = "Pack", packName = "BOX", defQty = 12m, defRef = $"U:{units["Pcs"]}" }]);
        async Task Opening(JsonElement p, string unit, decimal qty) =>
            Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", new
            {
                storeId = fg, date = Today, lines = new[] { new { productId = Id(p), productUnitId = UnitOf(p, unit), qty, rate = 50m } },
            })).Status);
        await Opening(red, "Pcs", 10m);
        await Opening(blue, "Pcs", 4m);
        await Opening(gold, "BOX", 1m);

        // Gold has documents in BOX, which the red tap does not have: refused, nothing changes.
        var refused = await owner.PostAsync($"/api/products/{Id(red)}/combine", new
        {
            attributeIds = new[] { Id(colour) }, targetValueIds = new[] { V("Red") },
            items = new object[] { new { productId = Id(blue), valueIds = new[] { V("Blue") } }, new { productId = Id(gold), valueIds = new[] { V("Gold") } } },
        });
        Assert.Equal(400, refused.Status);
        Assert.Equal(200, (await owner.GetAsync($"/api/products/{Id(blue)}")).Status);
        // The same colour twice is refused.
        Assert.Equal(400, (await owner.PostAsync($"/api/products/{Id(red)}/combine", new
        {
            attributeIds = new[] { Id(colour) }, targetValueIds = new[] { V("Red") }, items = new object[] { new { productId = Id(blue), valueIds = new[] { V("Red") } } },
        })).Status);

        var combined = await owner.PostAsync($"/api/products/{Id(red)}/combine", new
        {
            attributeIds = new[] { Id(colour) }, targetValueIds = new[] { V("Red") }, items = new object[] { new { productId = Id(blue), valueIds = new[] { V("Blue") } } },
        });
        Assert.True(combined.Status == 200, combined.Body.ToString());
        var variants = combined.Body.GetProperty("variants").EnumerateArray().Where(v => !v.GetProperty("isDefault").GetBoolean())
            .ToDictionary(v => v.GetProperty("name").GetString()!, v => v);
        Assert.Equal(("TAP-RED-RED", "TAP-BLUE"), (variants["Red"].GetProperty("sku").GetString(), variants["Blue"].GetProperty("sku").GetString()));
        Assert.Equal(110m, variants["Blue"].GetProperty("retailPrice").GetDecimal());   // its own price, kept as an override
        Assert.Equal(JsonValueKind.Null, variants["Red"].GetProperty("retailPrice").ValueKind);
        Assert.Equal(404, (await owner.GetAsync($"/api/products/{Id(blue)}")).Status);   // merged away

        // Stock and history moved: 10 red, 4 blue, all under the one product; the old SKU scans to the variant.
        var picker = (await owner.GetAsync($"/api/stock/products/{Id(red)}/variants?storeId={fg}")).Body.EnumerateArray()
            .ToDictionary(v => v.GetProperty("sku").GetString()!, v => v.GetProperty("qty").GetDecimal());
        Assert.Equal(new Dictionary<string, decimal> { ["TAP-RED-RED"] = 10m, ["TAP-BLUE"] = 4m }, picker);
        Assert.Equal(Id(variants["Blue"]), (await owner.GetAsync("/api/products/lookup?code=TAP-BLUE")).Body.GetProperty("variantId").GetGuid());
        var lines = new List<JsonElement>();
        foreach (var d in (await owner.GetAsync("/api/stock/documents")).Body.EnumerateArray())
            lines.AddRange((await owner.GetAsync($"/api/stock/documents/{Id(d)}")).Body.GetProperty("lines").EnumerateArray());
        var blueLine = lines.Single(l => l.GetProperty("variantSku").GetString() == "TAP-BLUE");
        Assert.Equal(Id(red), blueLine.GetProperty("productId").GetGuid());

        // A product that has colours already is not a target.
        Assert.Equal(409, (await owner.PostAsync($"/api/products/{Id(red)}/combine", new
        {
            attributeIds = new[] { Id(colour) }, targetValueIds = new[] { V("Red") }, items = new object[] { new { productId = Id(gold), valueIds = new[] { V("Gold") } } },
        })).Status);
    }
}
