using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Stock;

/// <summary>Store users: a store with users is worked only by them and stock managers; one with none stays open to all.</summary>
[Collection(ApiCollection.Name)]
public sealed class StoreUsersTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();
    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5)).ToString("yyyy-MM-dd");

    [Fact(DisplayName = "Store users: assigned stores are worked by their users and managers only; others neither see nor post in them")]
    public async Task OnlyAssignedUsers()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Stock);
        var owner = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await owner.LoginAsync(t.OwnerA.Email!)).Status);

        var role = await owner.PostAsync("/api/roles", new { name = "Storekeeper", permissions = new[] { Permissions.Stock.View, Permissions.Stock.Post, Permissions.Products.View } });
        Assert.True(role.Status == 201, role.Body.ToString());
        var keeper = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "keeper");
        var other = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "other");
        foreach (var u in new[] { keeper, other })
            Assert.Equal(204, (await owner.PutAsync($"/api/users/{u.Id}/roles", new { roleIds = new[] { Id(role.Body) } })).Status);

        var stores = (await owner.GetAsync("/api/stock/stores")).Body.EnumerateArray().ToList();
        var raw = stores.First(s => s.GetProperty("name").GetString() == "Raw store");
        Assert.Contains((await owner.GetAsync("/api/stock/stores/users")).Body.EnumerateArray(), u => u.GetProperty("id").GetGuid() == keeper.Id);
        var saved = await owner.PutAsync($"/api/stock/stores/{Id(raw)}", new
        {
            branchId = raw.GetProperty("branchId").GetGuid(), name = "Raw store", kind = raw.GetProperty("kind").GetString(), isActive = true, userIds = new[] { keeper.Id },
        });
        Assert.True(saved.Status == 200, saved.Body.ToString());
        Assert.Equal([keeper.Id], saved.Body.GetProperty("userIds").EnumerateArray().Select(x => x.GetGuid()));

        var pcs = Id((await owner.GetAsync("/api/products/units")).Body.EnumerateArray().Single(u => u.GetProperty("code").GetString() == "Pcs"));
        var p = (await owner.PostAsync("/api/products", new { sku = "SU-1", name = "SU-1", type = "Raw", baseUnitId = pcs })).Body;
        object Opening() => new { storeId = Id(raw), date = Today, lines = new[] { new { productId = Id(p), productUnitId = Id(p.GetProperty("units")[0]), qty = 1m, rate = 1m } } };

        var keeperClient = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await keeperClient.LoginAsync(keeper.Email!)).Status);
        var otherClient = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await otherClient.LoginAsync(other.Email!)).Status);

        static bool Sees(ApiResult r, Guid store) => r.Body.EnumerateArray().Any(s => s.GetProperty("id").GetGuid() == store);
        Assert.True(Sees(await keeperClient.GetAsync("/api/stock/stores"), Id(raw)));
        Assert.False(Sees(await otherClient.GetAsync("/api/stock/stores"), Id(raw)));
        Assert.True(Sees(await otherClient.GetAsync("/api/stock/stores"), Id(stores.First(s => s.GetProperty("name").GetString() == "Finished store"))));   // no users: open

        var keeperPost = await keeperClient.PostAsync("/api/stock/documents/opening", Opening());
        Assert.True(keeperPost.Status == 201, keeperPost.Body.ToString());
        Assert.Equal(403, (await otherClient.PostAsync("/api/stock/documents/opening", Opening())).Status);
        Assert.Equal(201, (await owner.PostAsync("/api/stock/documents/opening", Opening())).Status);     // stock managers work every store

        // Clearing the users opens the store again.
        Assert.Equal(200, (await owner.PutAsync($"/api/stock/stores/{Id(raw)}", new
        {
            branchId = raw.GetProperty("branchId").GetGuid(), name = "Raw store", kind = raw.GetProperty("kind").GetString(), isActive = true, userIds = Array.Empty<Guid>(),
        })).Status);
        Assert.Equal(201, (await otherClient.PostAsync("/api/stock/documents/opening", Opening())).Status);
    }
}
