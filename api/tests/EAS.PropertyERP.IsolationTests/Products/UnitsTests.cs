using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Products;

/// <summary>Module 05 — units of measure: standard set, fixed factors to the group's smallest unit, and the setup guards.</summary>
[Collection(ApiCollection.Name)]
public sealed class UnitsTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);
    private const string Url = "/api/products/units";

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static JsonElement ByCode(ApiResult list, string code) =>
        list.Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == code);

    private static Guid Id(JsonElement u) => u.GetProperty("id").GetGuid();
    private static decimal Factor(JsonElement u) => u.GetProperty("baseFactor").GetDecimal();

    private static object Body(string group, string name, string code, decimal qty, Guid? defUnitId, bool active = true) =>
        new { group, name, code, defQty = qty, defUnitId, isActive = active };

    [Fact(DisplayName = "Units: module switch gates the API; each tenant gets the standard set with fixed factors and sees only its own")]
    public async Task StandardSet()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(403, (await owner.GetAsync(Url)).Status);   // PRODUCTS is off

        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        owner = await LoginAsync(t.OwnerA.Email!);
        var list = await owner.GetAsync(Url);
        Assert.Equal(200, list.Status);
        Assert.Equal(19, list.Body.GetArrayLength());
        Assert.Equal((1000m, "Gram", "1 KG = 1000 Gram"), (Factor(ByCode(list, "KG")), ByCode(list, "KG").GetProperty("baseCode").GetString(),
            ByCode(list, "KG").GetProperty("definition").GetString()));
        Assert.Equal(1_000_000m, Factor(ByCode(list, "Ton")));
        Assert.Equal((144m, "1 Gross = 12 Dozen"), (Factor(ByCode(list, "Gross")), ByCode(list, "Gross").GetProperty("definition").GetString()));
        Assert.True(ByCode(list, "Pcs").GetProperty("isGroupBase").GetBoolean());
        Assert.True(ByCode(list, "KG").GetProperty("used").GetBoolean());   // MON and Ton are defined by it
        Assert.Equal(19, (await owner.GetAsync(Url)).Body.GetArrayLength());   // seeded once

        await data.EnableModuleAsync(t.B.Id, ErpModules.Products);
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        var listB = await ownerB.GetAsync(Url);
        Assert.NotEqual(Id(ByCode(list, "KG")), Id(ByCode(listB, "KG")));
        Assert.Equal(404, (await ownerB.PutAsync($"{Url}/{Id(ByCode(list, "KG"))}", Body("Weight", "Hijack", "HJ", 1, Id(ByCode(listB, "Gram"))))).Status);
        Assert.Equal(404, (await ownerB.DeleteAsync($"{Url}/{Id(ByCode(list, "Ton"))}")).Status);
    }

    [Fact(DisplayName = "Units: a new unit keeps its factor when its definer changes; names are unique; the smallest unit and definers are protected")]
    public async Task Rules()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var list = await owner.GetAsync(Url);
        var (gram, kg, pcs) = (ByCode(list, "Gram"), ByCode(list, "KG"), ByCode(list, "Pcs"));

        var bag = await owner.PostAsync(Url, Body("Weight", "Bag", "Bag", 50, Id(kg)));
        Assert.Equal(201, bag.Status);
        Assert.Equal((50_000m, "1 Bag = 50 KG"), (Factor(bag.Body), bag.Body.GetProperty("definition").GetString()));

        // Redefining KG does not move the units defined by it (factors are fixed when saved).
        Assert.Equal(200, (await owner.PutAsync($"{Url}/{Id(kg)}", Body("Weight", "Kilogram", "KG", 999, Id(gram)))).Status);
        list = await owner.GetAsync(Url);
        Assert.Equal((999m, 50_000m, 1_000_000m), (Factor(ByCode(list, "KG")), Factor(ByCode(list, "Bag")), Factor(ByCode(list, "Ton"))));

        Assert.Equal(409, (await owner.PostAsync(Url, Body("Weight", "Kilo", "kg", 1000, Id(gram)))).Status);   // short name taken (any case)
        Assert.Equal(409, (await owner.PostAsync(Url, Body("Weight", "Ton", "T2", 1000, Id(kg)))).Status);     // name taken
        Assert.Equal(400, (await owner.PostAsync(Url, Body("Weight", "Crate", "Crate", 10, Id(pcs)))).Status);  // definer of another group
        Assert.Equal(400, (await owner.PostAsync(Url, Body("Weight", "Crate", "Crate", 0, Id(kg)))).Status);    // quantity above 0

        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/{Id(gram)}")).Status);                                  // smallest unit
        Assert.Equal(409, (await owner.PutAsync($"{Url}/{Id(gram)}", Body("Weight", "Gram", "Gram", 1, null, active: false))).Status);
        Assert.Equal(409, (await owner.PutAsync($"{Url}/{Id(gram)}", Body("Count", "Gram", "Gram", 1, null))).Status);
        Assert.Equal(409, (await owner.DeleteAsync($"{Url}/{Id(kg)}")).Status);                                    // Bag, MON, Ton use it

        Assert.Equal(200, (await owner.PutAsync($"{Url}/{Id(bag.Body)}", Body("Weight", "Bag", "Bag", 50, Id(kg), active: false))).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"{Url}/{Id(bag.Body)}")).Status);
        Assert.DoesNotContain((await owner.GetAsync(Url)).Body.EnumerateArray(), u => u.GetProperty("code").GetString() == "Bag");
    }
}
