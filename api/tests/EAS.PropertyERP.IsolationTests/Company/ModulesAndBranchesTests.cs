using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Company;

/// <summary>ERP module 02: module switches per tenant, branches, users tied to branches.</summary>
[Collection(ApiCollection.Name)]
public sealed class ModulesAndBranchesTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static HashSet<string> Strings(ApiResult result, string name) =>
        result.Body.GetProperty(name).EnumerateArray().Select(x => x.GetString()!).ToHashSet();

    [Fact(DisplayName = "Module off → 403 module_disabled for everyone, its permissions vanish; on → works on the next request")]
    public async Task ModuleSwitch()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await LoginAsync(t.OwnerA.Email!);

        var off = await owner.GetAsync("/api/products");
        Assert.Equal((403, "module_disabled"), (off.Status, off.Code));
        Assert.DoesNotContain(Permissions.Products.View, Strings(await owner.GetAsync("/api/auth/me"), "permissions"));

        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        Assert.Equal(200, (await owner.GetAsync("/api/products")).Status);
        var me = await owner.GetAsync("/api/auth/me");
        Assert.Contains(Permissions.Products.View, Strings(me, "permissions"));
        Assert.Equal([ErpModules.Products], Strings(me, "modules"));

        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.Equal(403, (await ownerB.GetAsync("/api/products")).Status);   // another tenant is untouched

        await data.EnableModuleAsync(t.A.Id, ErpModules.Products, enabled: false);
        Assert.Equal("module_disabled", (await owner.GetAsync("/api/products")).Code);
    }

    [Fact(DisplayName = "Super admin API: list, switch on, unknown / planned module refused; tenant token refused")]
    public async Task PlatformApi()
    {
        var t = await data.TwoTenantsAsync();
        var admin = await data.UserAsync("platform", platformAdmin: true);
        var client = await LoginAsync(admin.Email!);
        var path = $"/api/platform/tenants/{t.A.Id}/modules";

        Assert.Equal(ErpModules.All.Count, (await client.GetAsync(path)).Body.GetArrayLength());
        Assert.Equal(200, (await client.PutAsync($"{path}/PRODUCTS", new { enabled = true })).Status);
        Assert.Equal("module_unknown", (await client.PutAsync($"{path}/NOPE", new { enabled = true })).Code);
        Assert.Equal("module_not_available", (await client.PutAsync($"{path}/PRODUCTION", new { enabled = true })).Code);

        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(403, (await owner.PutAsync($"{path}/PRODUCTS", new { enabled = false })).Status);
    }

    [Fact(DisplayName = "Role editor: only enabled modules' permissions; those of a module that is off are kept, not lost")]
    public async Task RolesFollowModules()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var created = await owner.PostAsync("/api/roles", new { name = "Stock clerk", permissions = new[] { Permissions.Products.View, Permissions.Users.View } });
        Assert.Equal(201, created.Status);
        var id = created.Str("id");

        await data.EnableModuleAsync(t.A.Id, ErpModules.Products, enabled: false);
        var refused = await owner.PostAsync("/api/roles", new { name = "Other", permissions = new[] { Permissions.Products.View } });
        Assert.Equal(400, refused.Status);
        Assert.Equal(200, (await owner.PutAsync($"/api/roles/{id}", new { name = "Stock clerk", permissions = new[] { Permissions.Users.View } })).Status);

        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        Assert.Contains(Permissions.Products.View, Strings(await owner.GetAsync($"/api/roles/{id}"), "permissions"));
    }

    [Fact(DisplayName = "Owner creates branches and ties a user to one; /me lists only that branch; owner sees all")]
    public async Task BranchesPerUser()
    {
        var t = await data.TwoTenantsAsync();
        var manager = await data.MemberWithRoleAsync(t.A.Id, SystemRoles.Viewer);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var branch = await owner.PostAsync("/api/branches", new { code = "lhr-2", name = "Lahore shop" });
        Assert.Equal(201, branch.Status);
        Assert.Equal("LHR-2", branch.Str("code"));
        Assert.Equal("branch_code_taken", (await owner.PostAsync("/api/branches", new { code = "LHR-2", name = "Other" })).Code);

        var id = branch.Str("id");
        var set = await owner.PutAsync($"/api/users/{manager.Id}/branches", new { branchIds = new[] { id }, defaultBranchId = id });
        Assert.Equal(200, set.Status);

        var mine = await (await LoginAsync(manager.Email!)).GetAsync("/api/auth/me");
        Assert.Equal(["Lahore shop"], mine.Body.GetProperty("branches").EnumerateArray().Select(b => b.GetProperty("name").GetString()!).ToArray());
        Assert.Equal(2, (await owner.GetAsync("/api/auth/me")).Body.GetProperty("branches").GetArrayLength());
    }

    [Fact(DisplayName = "Another tenant's branch can neither be read nor assigned")]
    public async Task BranchIsolation()
    {
        var t = await data.TwoTenantsAsync();
        var foreign = await data.BranchAsync(t.B.Id, "B2");
        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(404, (await owner.GetAsync($"/api/branches/{foreign}")).Status);
        Assert.Equal("branch_invalid", (await owner.PutAsync($"/api/users/{t.Both.Id}/branches", new { branchIds = new[] { foreign } })).Code);
    }

    [Fact(DisplayName = "Head office cannot be closed or deleted; a branch with users cannot be deleted; an empty one can")]
    public async Task BranchRules()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await LoginAsync(t.OwnerA.Email!);
        var head = (await owner.GetAsync("/api/branches")).Body.EnumerateArray().Single(b => b.GetProperty("isHeadOffice").GetBoolean()).GetProperty("id").GetString();
        Assert.Equal("head_office_locked", (await owner.DeleteAsync($"/api/branches/{head}")).Code);
        Assert.Equal("head_office_locked", (await owner.PutAsync($"/api/branches/{head}", new { code = "HO", name = "Head", isActive = false })).Code);

        var id = await data.BranchAsync(t.A.Id, "X1");
        await owner.PutAsync($"/api/users/{t.Both.Id}/branches", new { branchIds = new[] { id } });
        Assert.Equal("branch_in_use", (await owner.DeleteAsync($"/api/branches/{id}")).Code);
        var empty = await data.BranchAsync(t.A.Id, "X2");
        Assert.Equal(204, (await owner.DeleteAsync($"/api/branches/{empty}")).Status);
    }
}
