using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 06 step 3 — versioned bills of materials and the standard cost per piece.</summary>
[Collection(ApiCollection.Name)]
public sealed class BomTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/products";

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static decimal Dec(JsonElement e, string name) => e.GetProperty(name).GetDecimal();

    private static Guid UnitOf(JsonElement product, string code) =>
        Id(product.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("code").GetString() == code));

    [Fact(DisplayName = "BOM: material + labour + overhead − scrap per piece; a made material costs its own BOM; versions, loops and guards")]
    public async Task CostPerPiece()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);
        var u = (await owner.GetAsync($"{Url}/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);

        async Task<JsonElement> Product(string sku, string type, string baseCode, decimal? costRate, object[]? units = null, decimal? wpp = null)
        {
            var r = await owner.PostAsync(Url, new { sku, name = sku, type, baseUnitId = u[baseCode], costRate, weightPerPieceG = wpp, units = units ?? [] });
            Assert.Equal(201, r.Status);
            return r.Body;
        }

        var rod = await Product("ROD-12", "Raw", "KG", 1500m);
        var chips = await Product("CHIPS", "Scrap", "KG", 900m);
        var washer = await Product("WASHER", "Consumable", "Pcs", 2m, [new { kind = "Standard", unitId = u["Dozen"] }]);
        var body = await Product("BODY-050", "SemiFinished", "Pcs", null, wpp: 30m);
        var mora = await Product("MORA-050", "Finished", "Pcs", null);

        // Body: 100 Pcs from 4.2 KG rod leaving 0.6 KG chips; turning 3/pc; electricity 0.5/pc.
        object BodyBom(decimal rodKg) => new
        {
            outputQty = 100m,
            lines = new[] { new { componentId = Id(rod), productUnitId = UnitOf(rod, "KG"), qty = rodKg, scrapProductId = (Guid?)Id(chips), scrapQty = (decimal?)0.6m } },
            labour = new[] { new { operation = "Turning", rateType = "PerPiece", rate = 3m, hours = (decimal?)null } },
            overheads = new[] { new { name = "Electricity", basis = "PerPiece", value = 0.5m } },
        };
        var preview = await owner.PostAsync($"{Url}/{Id(body)}/boms/preview", BodyBom(4.2m));
        Assert.Equal(200, preview.Status);
        var bodyV1 = await owner.PostAsync($"{Url}/{Id(body)}/boms", BodyBom(4.2m));
        Assert.Equal(201, bodyV1.Status);
        var cost = bodyV1.Body.GetProperty("cost");
        // 6300 material + 300 labour + 50 overhead − 540 chips = 6110 for 100 → 61.1
        Assert.Equal((6300m, 300m, 50m, 540m, 6110m, 61.1m), (Dec(cost, "material"), Dec(cost, "labour"), Dec(cost, "overhead"), Dec(cost, "scrapValue"),
            Dec(cost, "total"), Dec(cost, "costPerUnit")));
        Assert.Equal(61.1m, Dec(preview.Body.GetProperty("cost"), "costPerUnit"));
        Assert.True(bodyV1.Body.GetProperty("isActive").GetBoolean());   // the first version is in use

        // Mora: 10 Pcs from 10 bodies (their BOM cost) and 2 Dozen washers; assembly 200/h × 0.5 h; 10% of material.
        var moraBom = new
        {
            outputQty = 10m,
            lines = new object[]
            {
                new { componentId = Id(body), productUnitId = UnitOf(body, "Pcs"), qty = 10m },
                new { componentId = Id(washer), productUnitId = UnitOf(washer, "Dozen"), qty = 2m },
            },
            labour = new[] { new { operation = "Assembly", rateType = "PerHour", rate = 200m, hours = (decimal?)0.5m } },
            overheads = new[] { new { name = "Wear", basis = "PercentOfMaterial", value = 10m } },
        };
        var moraV1 = await owner.PostAsync($"{Url}/{Id(mora)}/boms", moraBom);
        Assert.Equal(201, moraV1.Status);
        var line = moraV1.Body.GetProperty("lines")[0];
        Assert.Equal(("bom", 611m), (line.GetProperty("costSource").GetString(), Dec(line, "amount")));
        Assert.Equal(24m, Dec(moraV1.Body.GetProperty("lines")[1], "baseQty"));
        Assert.Equal(82.49m, Dec(moraV1.Body.GetProperty("cost"), "costPerUnit"));   // (611 + 48 + 100 + 65.9) / 10

        // A second body version is history until activated; then the mora costs the new body.
        var bodyV2 = await owner.PostAsync($"{Url}/{Id(body)}/boms", BodyBom(4.0m));
        Assert.Equal((2, false), (bodyV2.Body.GetProperty("version").GetInt32(), bodyV2.Body.GetProperty("isActive").GetBoolean()));
        Assert.Equal(200, (await owner.PostAsync($"{Url}/{Id(body)}/boms/{Id(bodyV2.Body)}/activate", new { })).Status);
        var versions = (await owner.GetAsync($"{Url}/{Id(body)}/boms")).Body;
        Assert.Equal((2, true, 58.1m), (versions.GetArrayLength(), versions[0].GetProperty("isActive").GetBoolean(), Dec(versions[0], "costPerUnit")));
        var moraNow = await owner.GetAsync($"{Url}/{Id(mora)}/boms/{Id(moraV1.Body)}");
        Assert.Equal(79.19m, Dec(moraNow.Body.GetProperty("cost"), "costPerUnit"));   // (581 + 48 + 100 + 62.9) / 10

        // Loops, own material, non-made products.
        var loop = await owner.PostAsync($"{Url}/{Id(body)}/boms", new
        {
            outputQty = 1m, lines = new[] { new { componentId = Id(mora), productUnitId = UnitOf(mora, "Pcs"), qty = 1m } },
        });
        Assert.Equal(400, loop.Status);
        Assert.Equal("product_bom_invalid", loop.Code);
        Assert.Contains("loop", loop.Body.ToString());
        Assert.Equal(400, (await owner.PostAsync($"{Url}/{Id(body)}/boms", new
        {
            outputQty = 1m, lines = new[] { new { componentId = Id(body), productUnitId = UnitOf(body, "Pcs"), qty = 1m } },
        })).Status);
        Assert.Equal(400, (await owner.PostAsync($"{Url}/{Id(rod)}/boms", BodyBom(1m))).Status);

        // Guards: the version in use, used materials and units, a made product's type.
        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/{Id(body)}/boms/{Id(bodyV2.Body)}")).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/{Id(body)}/boms/{Id(bodyV1.Body)}")).Status);
        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/{Id(rod)}")).Status);
        Assert.Equal(409, (await owner.PutAsync($"{Url}/{Id(washer)}", new { sku = "WASHER", name = "WASHER", type = "Consumable", baseUnitId = u["Pcs"] })).Status);
        Assert.Equal(400, (await owner.PutAsync($"{Url}/{Id(mora)}", new { sku = "MORA-050", name = "MORA-050", type = "Trading", baseUnitId = u["Pcs"] })).Status);

        // A material with no cost is counted as 0 and named.
        var seal = await Product("SEAL", "Consumable", "Pcs", null);
        var missing = await owner.PostAsync($"{Url}/{Id(mora)}/boms/preview", new
        {
            outputQty = 1m, lines = new[] { new { componentId = Id(seal), productUnitId = UnitOf(seal, "Pcs"), qty = 1m } },
        });
        Assert.Equal("SEAL has no cost rate", missing.Body.GetProperty("cost").GetProperty("missing")[0].GetString());

        // Tenants see only their own.
        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var ownerB = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await ownerB.LoginAsync(t.OwnerB.Email!)).Status);
        Assert.Equal(404, (await ownerB.GetAsync($"{Url}/{Id(mora)}/boms")).Status);
        Assert.Equal(404, (await ownerB.GetAsync($"{Url}/{Id(mora)}/boms/{Id(moraV1.Body)}")).Status);
    }
}
