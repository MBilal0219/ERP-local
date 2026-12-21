using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>ERP module 02b step 2: the module → page → permission catalog.</summary>
public sealed class AccessCatalogTests
{
    [Fact(DisplayName = "Access catalog: each permission once, under its first page, with the other pages it opens")]
    public void Catalog_ListsEachPermissionOnce()
    {
        var modules = AccessCatalog.Build(_ => true);
        var codes = modules.SelectMany(m => m.Pages).SelectMany(p => p.Permissions).Select(p => p.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal(Permissions.All.Select(p => p.Code).Order(), codes.Order());

        var sales = modules.Single(m => m.Code == ErpModules.Sales);
        var invoices = sales.Pages.Single(p => p.Key == "sales.invoices");
        Assert.Equal([Permissions.Sales.View, Permissions.Sales.Manage, Permissions.Sales.Post], invoices.Permissions.Select(p => p.Code));
        Assert.True(invoices.Permissions[0].OpensPage);
        Assert.Contains("Receivables", invoices.Permissions[0].AlsoOn);
        Assert.DoesNotContain(sales.Pages, p => p.Key == "sales.receivables");   // nothing of its own left to list

        Assert.Equal(AccessCatalog.AdministrationName, modules[^1].Name);
        Assert.Null(modules[^1].Code);
    }

    [Fact(DisplayName = "Access catalog: modules that are off are left out")]
    public void Catalog_SkipsModulesThatAreOff()
    {
        var modules = AccessCatalog.Build(code => Permissions.Find(code)!.ErpModule is null);
        Assert.Equal([AccessCatalog.AdministrationName], modules.Select(m => m.Name));
    }
}

/// <summary>ERP module 02b step 2: per-user Grant / Deny on top of the roles.</summary>
[Collection(ApiCollection.Name)]
public sealed class UserAccessTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static List<string> Strings(JsonElement body, string name) =>
        body.GetProperty(name).EnumerateArray().Select(x => x.GetString()!).ToList();

    private static List<string> MenuKeys(JsonElement me) =>
        me.GetProperty("menu").EnumerateArray()
            .SelectMany(s => s.GetProperty("items").EnumerateArray())
            .SelectMany(i => i.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array ? c.EnumerateArray().ToList() : [i])
            .Select(i => i.GetProperty("key").GetString()!)
            .ToList();

    [Fact(DisplayName = "Grant opens a page and its API for one user only; Deny closes one their role gives; both show on the next /me")]
    public async Task GrantAndDeny()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var role = await owner.PostAsync("/api/roles", new { name = "Cashier", permissions = new[] { Permissions.Audit.View } });
        var roleId = role.Body.GetProperty("id").GetGuid();

        var ali = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "ali");
        var bilal = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "bilal");
        foreach (var u in new[] { ali, bilal })
            Assert.Equal(204, (await owner.PutAsync($"/api/users/{u.Id}/roles", new { roleIds = new[] { roleId } })).Status);
        var aliClient = await LoginAsync(ali.Email!);
        var bilalClient = await LoginAsync(bilal.Email!);
        Assert.Equal(403, (await aliClient.GetAsync("/api/products")).Status);

        var set = await owner.PutAsync($"/api/users/{ali.Id}/access", new { grant = new[] { Permissions.Products.View }, deny = new[] { Permissions.Audit.View } });
        Assert.Equal(200, set.Status);
        Assert.Equal([Permissions.Audit.View], Strings(set.Body, "fromRoles"));
        Assert.Equal([Permissions.Products.View], Strings(set.Body, "effective"));

        Assert.Equal(200, (await aliClient.GetAsync("/api/products")).Status);
        Assert.Equal(403, (await aliClient.GetAsync("/api/audit")).Status);
        var menu = MenuKeys((await aliClient.GetAsync("/api/auth/me")).Body);
        Assert.Contains("products.items", menu);
        Assert.DoesNotContain("admin.audit", menu);

        Assert.Equal(403, (await bilalClient.GetAsync("/api/products")).Status);   // same role, no grant
        Assert.Equal(200, (await bilalClient.GetAsync("/api/audit")).Status);

        // A Deny beats a role that gives the permission later on, too.
        await owner.PutAsync($"/api/roles/{roleId}", new { name = "Cashier", permissions = new[] { Permissions.Audit.View, Permissions.Users.View } });
        Assert.Equal(403, (await aliClient.GetAsync("/api/audit")).Status);
        Assert.Equal(200, (await aliClient.GetAsync("/api/users")).Status);

        // Clearing both lists gives the role back.
        Assert.Equal(200, (await owner.PutAsync($"/api/users/{ali.Id}/access", new { grant = Array.Empty<string>(), deny = Array.Empty<string>() })).Status);
        Assert.Equal(200, (await aliClient.GetAsync("/api/audit")).Status);
        Assert.Equal(403, (await aliClient.GetAsync("/api/products")).Status);
    }

    [Fact(DisplayName = "A module that is off beats a Grant; the owner's access cannot be changed; bad codes are refused")]
    public async Task Rules()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var member = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "member");
        var path = $"/api/users/{member.Id}/access";

        Assert.Equal(200, (await owner.PutAsync(path, new { grant = new[] { Permissions.Products.Manage }, deny = Array.Empty<string>() })).Status);
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products, enabled: false);
        var access = await owner.GetAsync(path);
        Assert.Equal([Permissions.Products.Manage], Strings(access.Body, "grant"));        // kept for when the module comes back
        Assert.DoesNotContain(Permissions.Products.Manage, Strings(access.Body, "effective"));

        Assert.Equal("permission_unknown", (await owner.PutAsync(path, new { grant = new[] { "Nope.View" } })).Code);
        Assert.Equal("permission_unknown", (await owner.PutAsync(path, new { grant = new[] { Permissions.Audit.View }, deny = new[] { Permissions.Audit.View } })).Code);
        Assert.Equal("permission_unknown", (await owner.PutAsync(path, new { grant = new[] { Permissions.Sales.View } })).Code);   // SALES is off
        Assert.Equal("owner_roles_locked", (await owner.PutAsync($"/api/users/{t.OwnerA.Id}/access", new { grant = new[] { Permissions.Audit.View } })).Code);

        var viewer = await LoginAsync(member.Email!);
        Assert.Equal(200, (await viewer.GetAsync(path)).Status);                                         // Roles.View
        Assert.Equal(403, (await viewer.PutAsync(path, new { grant = new[] { Permissions.Users.Manage } })).Status);   // needs Roles.Manage
    }

    [Fact(DisplayName = "Access catalog endpoint lists module → page → permissions of the enabled modules")]
    public async Task CatalogEndpoint()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var body = (await owner.GetAsync("/api/access/catalog")).Body;
        Assert.Equal(["Products and units", "Administration"], body.EnumerateArray().Select(m => m.GetProperty("name").GetString()));
        var items = body[0].GetProperty("pages").EnumerateArray().Single(p => p.GetProperty("key").GetString() == "products.items");
        Assert.Equal([Permissions.Products.View, Permissions.Products.Manage],
            items.GetProperty("permissions").EnumerateArray().Select(p => p.GetProperty("code").GetString()));
    }
}
