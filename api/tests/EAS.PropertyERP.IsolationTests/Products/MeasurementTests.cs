using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 05 — the Measurement Designer: Single / Dual / Structured templates, their rules, and products that use them.</summary>
[Collection(ApiCollection.Name)]
public sealed class MeasurementTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/products/measurements";

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static Guid Id(JsonElement x) => x.GetProperty("id").GetGuid();
    private static object L(string caption, Guid? unitId = null, decimal? qty = null, bool rate = false) =>
        new { caption, unitId, qty, isRateUnit = rate, allowTransaction = true };

    [Fact(DisplayName = "Measurements: single, dual and structured templates; key, levels and default rules; in use cannot be deleted; tenants apart")]
    public async Task Designer()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var u = (await owner.GetAsync("/api/products/units")).Body.EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, Id);

        var single = await owner.PostAsync(Url, new { name = "Pieces", key = "pcs", mode = "Single", isDefault = true, levels = new[] { L("", u["Pcs"]) } });
        Assert.Equal(201, single.Status);
        Assert.Equal(("PCS", "Pcs", true), (single.Body.GetProperty("key").GetString(), single.Body.GetProperty("summary").GetString(), single.Body.GetProperty("isDefault").GetBoolean()));

        var dual = await owner.PostAsync(Url, new { name = "Than-Gazana", key = "THAN_GAZ", mode = "Dual", levels = new[] { L("THAN", qty: 300), L("Gaz", u["Gaz"], rate: true) } });
        Assert.Equal(201, dual.Status);
        Assert.Equal("THAN × Gaz (usual 300)", dual.Body.GetProperty("summary").GetString());
        Assert.Equal(u["Gaz"], dual.Body.GetProperty("baseUnitId").GetGuid());

        var structured = await owner.PostAsync(Url, new
        {
            name = "Carton to Piece", key = "CARTON_PIECE", mode = "Structured", isDefault = true,
            levels = new[] { L("Carton", qty: 12), L("Box", qty: 10), L("", u["Pcs"]) },
        });
        Assert.Equal(201, structured.Status);
        Assert.Equal("1 Carton = 12 Box · 1 Box = 10 Pcs", structured.Body.GetProperty("summary").GetString());
        var list = (await owner.GetAsync(Url)).Body.EnumerateArray().ToList();
        Assert.Equal(["Carton to Piece"], list.Where(c => c.GetProperty("isDefault").GetBoolean()).Select(c => c.GetProperty("name").GetString()));   // one default

        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Two", key = "TWO", mode = "Single", levels = new[] { L("", u["Pcs"]), L("", u["KG"]) } })).Status);
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Dual unit", key = "DU", mode = "Dual", levels = new[] { L("", u["Dozen"]), L("", u["Gaz"]) } })).Status);   // count is a name
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Clash", key = "CL", mode = "Structured", levels = new[] { L("Dozen", qty: 2), L("", u["Pcs"]) } })).Status);   // a unit's name
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Mixed", key = "MX", mode = "Structured", levels = new[] { L("", u["KG"], 2), L("", u["Pcs"]) } })).Status);    // groups
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "No qty", key = "NQ", mode = "Structured", levels = new[] { L("Crate"), L("", u["Pcs"]) } })).Status);
        Assert.Equal(400, (await owner.PostAsync(Url, new { name = "Bad key", key = "x", mode = "Single", levels = new[] { L("", u["Pcs"]) } })).Status);
        Assert.Equal(409, (await owner.PostAsync(Url, new { name = "Other", key = "PCS", mode = "Single", levels = new[] { L("", u["Pcs"]) } })).Status);
        Assert.Equal(400, (await owner.PutAsync($"{Url}/{Id(single.Body)}", new { name = "Pieces", key = "PIECES", mode = "Single", levels = new[] { L("", u["Pcs"]) } })).Status);   // key is permanent

        // A product set up from a template keeps it; the template then cannot be deleted, and its mode cannot change.
        var product = await owner.PostAsync("/api/products", new { name = "Lawn", type = "Trading", baseUnitId = u["Gaz"], measureCombinationId = Id(dual.Body) });
        Assert.Equal(201, product.Status);
        Assert.Equal(Id(dual.Body), product.Body.GetProperty("measureCombinationId").GetGuid());
        Assert.Equal(1, (await owner.GetAsync(Url)).Body.EnumerateArray().Single(c => Id(c) == Id(dual.Body)).GetProperty("productCount").GetInt32());
        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/{Id(dual.Body)}")).Status);
        Assert.Equal(409, (await owner.PutAsync($"{Url}/{Id(dual.Body)}", new { name = "Than-Gazana", key = "THAN_GAZ", mode = "Single", levels = new[] { L("", u["Gaz"]) } })).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/{Id(single.Body)}")).Status);

        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Empty((await ownerB.GetAsync(Url)).Body.EnumerateArray());
        Assert.Equal(404, (await ownerB.DeleteAsync($"{Url}/{Id(structured.Body)}")).Status);
        Assert.Equal(400, (await ownerB.PostAsync("/api/products", new { name = "Steal", type = "Trading", baseUnitId = u["Gaz"], measureCombinationId = Id(dual.Body) })).Status);
    }
}
