using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06 — categories, families, products with their unit grid, prices and the base-unit conversion.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProductsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/products";

    private async Task<AuthClient> OwnerAsync(TwoTenants t, bool b = false)
    {
        await data.EnableModuleAsync(b ? t.B.Id : t.A.Id, ErpModules.Products);
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync((b ? t.OwnerB : t.OwnerA).Email!)).Status);
        return client;
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static async Task<Dictionary<string, Guid>> UnitsAsync(AuthClient c) =>
        (await c.GetAsync($"{Url}/units")).Body.EnumerateArray().ToDictionary(u => u.GetProperty("code").GetString()!, Id);

    private static JsonElement Row(JsonElement product, string code) =>
        product.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == code);

    [Fact(DisplayName = "Catalog: category tree with paths, no loops, unique names; used rows cannot be deleted; tenants see only their own")]
    public async Task Catalog()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var fg = await owner.PostAsync($"{Url}/categories", new { name = "Finished goods" });
        Assert.Equal(201, fg.Status);
        var mora = await owner.PostAsync($"{Url}/categories", new { parentId = Id(fg.Body), name = "Mora mechanisms" });
        Assert.Equal("Finished goods › Mora mechanisms", mora.Body.GetProperty("path").GetString());
        Assert.Equal(409, (await owner.PostAsync($"{Url}/categories", new { parentId = Id(fg.Body), name = "mora MECHANISMS" })).Status);
        Assert.Equal(400, (await owner.PutAsync($"{Url}/categories/{Id(fg.Body)}", new { parentId = Id(mora.Body), name = "Finished goods" })).Status);

        var family = await owner.PostAsync($"{Url}/families", new { categoryId = Id(mora.Body), name = "Mora mechanism heavy" });
        Assert.Equal(201, family.Status);
        Assert.Equal("Finished goods › Mora mechanisms", family.Body.GetProperty("categoryPath").GetString());
        Assert.Equal(409, (await owner.PostAsync($"{Url}/families", new { name = "Mora mechanism heavy" })).Status);
        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/categories/{Id(fg.Body)}")).Status);     // has a sub-category
        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/categories/{Id(mora.Body)}")).Status);   // has a family

        var ownerB = await OwnerAsync(t, b: true);
        Assert.Equal(0, (await ownerB.GetAsync($"{Url}/categories")).Body.GetArrayLength());
        Assert.Equal(404, (await ownerB.DeleteAsync($"{Url}/families/{Id(family.Body)}")).Status);
        Assert.Equal(400, (await ownerB.PostAsync($"{Url}/families", new { categoryId = Id(fg.Body), name = "Stolen" })).Status);

        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/families/{Id(family.Body)}")).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/categories/{Id(mora.Body)}")).Status);
    }

    [Fact(DisplayName = "Products: unit grid with packings, overrides and weight per piece; 2 Gross = 288 Pcs; unit prices fall back to base × factor")]
    public async Task UnitGrid()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var u = await UnitsAsync(owner);
        var family = await owner.PostAsync($"{Url}/families", new { name = "Mora mechanism heavy" });

        var body = new
        {
            sku = "MM-H-050", name = "Mora mechanism heavy 1/2\"", type = "Finished", baseUnitId = u["Pcs"], familyId = Id(family.Body), weightPerPieceG = (decimal?)38m,
            attributes = new[] { new { name = "Size", value = "1/2\"" }, new { name = "Finish", value = "Chrome" } },
            units = new object[]
            {
                new { kind = "Standard", unitId = u["Pcs"], retail = 10m, wholesale = 9m },
                new { kind = "Standard", unitId = u["Dozen"] },
                new { kind = "Standard", unitId = u["Gross"], retail = 1400m, isSaleDefault = true },
                new { kind = "Standard", unitId = u["KG"] },
                new { kind = "Pack", packName = "PKT500", defQty = 500m, defRef = $"U:{u["Pcs"]}", allowLineOverride = true },
                new { kind = "Pack", packName = "Carton", defQty = 4m, defRef = "P:PKT500" },
            },
        };
        var created = await owner.PostAsync(Url, body);
        Assert.Equal(201, created.Status);
        var p = created.Body;
        Assert.Equal(("Pcs", 2), (p.GetProperty("baseUnitCode").GetString(), p.GetProperty("attributes").GetArrayLength()));
        Assert.Equal((12m, 144m, 500m, 2000m), (Row(p, "Dozen").GetProperty("factorToBase").GetDecimal(), Row(p, "Gross").GetProperty("factorToBase").GetDecimal(),
            Row(p, "PKT500").GetProperty("factorToBase").GetDecimal(), Row(p, "Carton").GetProperty("factorToBase").GetDecimal()));
        Assert.Equal("1 Carton = 4 PKT500 = 2,000 Pcs", Row(p, "Carton").GetProperty("definition").GetString());
        var kg = Row(p, "KG");
        Assert.True(kg.GetProperty("byWeight").GetBoolean());
        Assert.Equal(26.3157894737m, kg.GetProperty("factorToBase").GetDecimal());   // 1000 g / 38 g
        Assert.True(Row(p, "Pcs").GetProperty("isPurchaseDefault").GetBoolean());       // none chosen = the base unit
        Assert.True(Row(p, "Gross").GetProperty("isSaleDefault").GetBoolean());

        // The shared conversion: lines copy the factor and keep the base quantity (3 decimals).
        var gross = await owner.GetAsync($"{Url}/{Id(p)}/convert?unitId={Id(Row(p, "Gross"))}&qty=2");
        Assert.Equal(200, gross.Status);
        Assert.Equal((288m, "2 Gross (288 Pcs)", 2800m), (gross.Body.GetProperty("baseQty").GetDecimal(), gross.Str("text"), gross.Body.GetProperty("retailRate").GetDecimal() * 2));
        var dozen = await owner.GetAsync($"{Url}/{Id(p)}/convert?unitId={Id(Row(p, "Dozen"))}&qty=1");
        Assert.Equal((120m, 108m), (dozen.Body.GetProperty("retailRate").GetDecimal(), dozen.Body.GetProperty("wholesaleRate").GetDecimal()));   // base × 12
        var byKg = await owner.GetAsync($"{Url}/{Id(p)}/convert?unitId={Id(kg)}&qty=1.5");
        Assert.Equal(39.474m, byKg.Body.GetProperty("baseQty").GetDecimal());

        // Saving again keeps each unit's id; a removed packing goes; the list shows the units.
        var update = await owner.PutAsync($"{Url}/{Id(p)}", body with { units = body.units[..5] });
        Assert.Equal(200, update.Status);
        Assert.Equal(Id(Row(p, "Gross")), Id(Row(update.Body, "Gross")));
        Assert.DoesNotContain(update.Body.GetProperty("units").EnumerateArray(), r => r.GetProperty("code").GetString() == "Carton");
        var list = await owner.GetAsync($"{Url}?familyId={Id(family.Body)}");
        Assert.Equal("Pcs · Dozen · Gross · KG · PKT500", list.Body[0].GetProperty("unitsText").GetString());

        // Guards.
        Assert.Equal(409, (await owner.PostAsync(Url, body with { name = "Another name" })).Status);   // SKU taken
        Assert.Equal(400, (await owner.PostAsync(Url, body with { sku = "MM-2", name = "No weight", weightPerPieceG = (decimal?)null })).Status);   // KG on a piece item
        Assert.Equal(400, (await owner.PostAsync(Url, body with
        {
            sku = "MM-3", name = "Bad pack", units = new object[] { new { kind = "Pack", packName = "Box", defQty = 2m, defRef = "P:Later" } },
        })).Status);
        Assert.Equal(400, (await owner.PostAsync(Url, body with
        {
            sku = "MM-4", name = "Named like a unit", units = new object[] { new { kind = "Pack", packName = "dozen", defQty = 12m, defRef = $"U:{u["Pcs"]}" } },
        })).Status);

        // Tenants see only their own.
        var ownerB = await OwnerAsync(t, b: true);
        Assert.Equal(404, (await ownerB.GetAsync($"{Url}/{Id(p)}")).Status);
        Assert.Equal(0, (await ownerB.GetAsync(Url)).Body.GetArrayLength());
        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/{Id(p)}")).Status);
    }

    [Fact(DisplayName = "Products: a KG item may override MON per product when the master unit allows it; fixed units refuse")]
    public async Task Overrides()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        var u = await UnitsAsync(owner);
        object Rod(string sku, object[] units) => new { sku, name = $"Brass rod {sku}", type = "Raw", baseUnitId = u["KG"], units };

        var rod = await owner.PostAsync(Url, Rod("ROD-12", [
            new { kind = "Standard", unitId = u["MON"], defQty = 42m, defRef = $"U:{u["KG"]}" },
            new { kind = "Standard", unitId = u["Ton"] },
            new { kind = "Pack", packName = "Bundle", defQty = 2m, defRef = $"U:{u["MON"]}" },
        ]));
        Assert.Equal(201, rod.Status);
        Assert.True(Row(rod.Body, "MON").GetProperty("isOverride").GetBoolean());
        Assert.Equal((42m, 1000m, 84m), (Row(rod.Body, "MON").GetProperty("factorToBase").GetDecimal(), Row(rod.Body, "Ton").GetProperty("factorToBase").GetDecimal(),
            Row(rod.Body, "Bundle").GetProperty("factorToBase").GetDecimal()));   // the bundle uses this product's MON

        // An override equal to the master is no override; Gram is a fixed unit; a count unit needs the weight per piece.
        var same = await owner.PostAsync(Url, Rod("ROD-17", [new { kind = "Standard", unitId = u["MON"], defQty = 40m, defRef = $"U:{u["KG"]}" }]));
        Assert.False(Row(same.Body, "MON").GetProperty("isOverride").GetBoolean());
        Assert.Equal(400, (await owner.PostAsync(Url, Rod("ROD-20", [new { kind = "Standard", unitId = u["Gram"], defQty = 2m, defRef = $"U:{u["Ratti"]}" }]))).Status);
        Assert.Equal(400, (await owner.PostAsync(Url, Rod("ROD-21", [new { kind = "Standard", unitId = u["Pcs"] }]))).Status);
    }

    [Fact(DisplayName = "Item master: an empty SKU takes the next ITM number; brand, H.S. code, levels, preferred vendor, scan and picture are kept")]
    public async Task ItemMaster()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await OwnerAsync(t);
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var u = await UnitsAsync(owner);
        var vendor = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Vendor", profile = new { name = "Race Metals" } })).Body);
        var customer = Id((await owner.PostAsync("/api/accounts/parties", new { type = "Customer", profile = new { name = "Not a vendor" } })).Body);

        var first = await owner.PostAsync(Url, new
        {
            sku = "", name = "Brass rod 12 mm", type = "Raw", baseUnitId = u["KG"], brand = " Race ", hsCode = "7407.2100", minimumLevel = 5m, reorderLevel = 20m,
            preferredVendorId = vendor, scanRequired = true, externalQr = "LOT-77",
        });
        Assert.True(first.Status == 201, first.Body.ToString());
        var p = first.Body;
        Assert.Equal(("ITM-00001", "Race", "7407.2100", 5m), (p.GetProperty("sku").GetString(), p.GetProperty("brand").GetString(),
            p.GetProperty("hsCode").GetString(), p.GetProperty("minimumLevel").GetDecimal()));
        Assert.Equal(("Race Metals", true, false), (p.GetProperty("preferredVendorName").GetString(), p.GetProperty("scanRequired").GetBoolean(), p.GetProperty("hasImage").GetBoolean()));
        var second = await owner.PostAsync(Url, new { name = "Brass rod 16 mm", type = "Raw", baseUnitId = u["KG"] });
        Assert.True(second.Status == 201, second.Body.ToString());
        Assert.Equal("ITM-00002", second.Body.GetProperty("sku").GetString());

        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Wrong vendor", type = "Raw", baseUnitId = u["KG"], preferredVendorId = customer })).Status);
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Min above reorder", type = "Raw", baseUnitId = u["KG"], minimumLevel = 9m, reorderLevel = 2m })).Status);
        Assert.Equal(400, (await owner.PutAsync($"{Url}/{Id(p)}", new { sku = "", name = "Brass rod 12 mm", type = "Raw", baseUnitId = u["KG"] })).Status);

        // Multi-vendor batch turns batches and scanning on; one dual packing (than + gaz) per product.
        var multi = await owner.PostAsync(Url, new { name = "Falcon cloth", type = "Trading", baseUnitId = u["KG"], multiVendorBatch = true });
        Assert.Equal((true, true, true), (multi.Body.GetProperty("multiVendorBatch").GetBoolean(), multi.Body.GetProperty("isBatchTracked").GetBoolean(),
            multi.Body.GetProperty("scanRequired").GetBoolean()));
        var twoDuals = new object[]
        {
            new { kind = "Pack", packName = "Than", defQty = 50m, defRef = $"U:{u["KG"]}", allowLineOverride = true, isActive = true },
            new { kind = "Pack", packName = "Bale", defQty = 90m, defRef = $"U:{u["KG"]}", allowLineOverride = true, isActive = true },
        };
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Two duals", type = "Trading", baseUnitId = u["KG"], units = twoDuals })).Status);

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        Assert.Equal(204, (await owner.GetAsync($"{Url}/{Id(p)}/image")).Status);
        var img = await owner.PostFileAsync($"{Url}/{Id(p)}/image", png, "rod.png");
        Assert.True(img.Status == 200, img.Body.ToString());
        Assert.StartsWith("data:image/png;base64,", img.Body.GetProperty("dataUrl").GetString());
        Assert.Equal(400, (await owner.PostFileAsync($"{Url}/{Id(p)}/image", "<svg/>"u8.ToArray(), "x.svg")).Status);
        Assert.True((await owner.GetAsync($"{Url}/{Id(p)}")).Body.GetProperty("hasImage").GetBoolean());

        var row = (await owner.GetAsync(Url)).Body.EnumerateArray().Single(r => Id(r) == Id(p));
        Assert.Equal(("Race Metals", true), (row.GetProperty("preferredVendorName").GetString(), row.GetProperty("scanRequired").GetBoolean()));

        // Product info print: on the letterhead, with its fields, units and the picture.
        var profile = await owner.PostAsync($"/api/print/products/{Id(p)}", new { });
        Assert.True(profile.Status == 200, profile.Body.ToString());
        var html = profile.Body.GetProperty("html").GetString()!;
        Assert.Contains("Brass rod 12 mm", html);
        Assert.Contains("Race Metals", html);
        Assert.Contains("Units and prices", html);
        Assert.Contains("data:image/png;base64,", html);
        Assert.Contains("@top-left { content: \"\"; }", html);   // no browser header / footer (address, date) on the paper

        var ownerB = await OwnerAsync(t, b: true);
        Assert.Equal(404, (await ownerB.GetAsync($"{Url}/{Id(p)}/image")).Status);
        Assert.Equal(404, (await ownerB.DeleteAsync($"{Url}/{Id(p)}/image")).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/{Id(p)}/image")).Status);
        Assert.Equal(204, (await owner.GetAsync($"{Url}/{Id(p)}/image")).Status);
    }
}
