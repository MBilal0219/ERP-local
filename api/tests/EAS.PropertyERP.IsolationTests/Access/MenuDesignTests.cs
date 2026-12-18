using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>ERP module 02b step 3: layout rules.</summary>
public sealed class MenuLayoutRulesTests
{
    private static MenuLayoutNode Page(string key) => MenuLayoutNode.ForPage(key);

    [Fact(DisplayName = "Rules: the default layout is valid and survives a save and a read")]
    public void Default_RoundTrips()
    {
        Assert.Empty(MenuLayoutRules.Problems(MenuCatalog.DefaultLayout));
        var back = MenuLayoutRules.Deserialize(MenuLayoutRules.Serialize(MenuCatalog.DefaultLayout))!;
        Assert.Equal(MenuLayoutRules.Serialize(MenuCatalog.DefaultLayout), MenuLayoutRules.Serialize(back));
        Assert.Null(MenuLayoutRules.Deserialize("{ not json"));
    }

    [Fact(DisplayName = "Rules: no folder in a folder, a page once, not placed and hidden, names required")]
    public void Problems_Found()
    {
        var inner = MenuLayoutNode.ForFolder("f2", "Inner", "lucideFolder", [Page("sales.invoices")]);
        var layout = new MenuLayout(
        [
            new("s1", "Payments", [MenuLayoutNode.ForFolder("f1", "Stock payments", "lucideHandCoins", [Page("purchasing.payables"), inner])]),
            new("s2", " ", [Page("purchasing.payables"), Page("sales.receivables")]),
        ], ["sales.receivables"]);

        var problems = MenuLayoutRules.Problems(layout);
        Assert.Contains(problems, p => p.StartsWith("Max 2 levels"));
        Assert.Contains(problems, p => p.Contains("placed more than once"));
        Assert.Contains(problems, p => p.Contains("both placed and hidden"));
        Assert.Contains(problems, p => p.Contains("A section needs a name"));
    }
}

/// <summary>ERP module 02b step 3: the designer API and what users then get.</summary>
[Collection(ApiCollection.Name)]
public sealed class MenuDesignTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static List<string> Sections(JsonElement me) =>
        me.GetProperty("menu").EnumerateArray().Select(s => s.GetProperty("label").GetString()!).ToList();

    private static object Payments(string label) => new
    {
        sections = new object[]
        {
            new { id = "s1", label, items = new object[]
            {
                new { type = "folder", id = "f1", label = "Stock payments", icon = "lucideHandCoins", items = new object[]
                {
                    new { type = "page", key = "admin.audit", label = "Who did what" },
                }},
            }},
        },
        hidden = new[] { "admin.users" },
    };

    [Fact(DisplayName = "Company sidebar: a draft is not live, publish is; a stale version is refused; module off → 403")]
    public async Task CompanyDraftAndPublish()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.SidebarDesign);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var member = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "menu-member");
        var client = await LoginAsync(member.Email!);
        Assert.Equal(["Overview", "Administration"], Sections((await client.GetAsync("/api/auth/me")).Body));

        var catalog = (await owner.GetAsync("/api/menu/catalog")).Body;
        Assert.Contains(catalog.GetProperty("pages").EnumerateArray(), p => p.GetProperty("key").GetString() == "admin.sidebar");
        Assert.Equal(2, catalog.GetProperty("maxDepth").GetInt32());

        var start = (await owner.GetAsync("/api/menu/layouts/company")).Body;
        Assert.False(start.GetProperty("hasOwn").GetBoolean());
        Assert.Equal(0, start.GetProperty("version").GetInt32());

        var draft = await owner.PutAsync("/api/menu/layouts/company/draft", new { layout = Payments("Payments"), version = 0 });
        Assert.Equal(200, draft.Status);
        Assert.Equal(1, draft.Body.GetProperty("version").GetInt32());
        Assert.Equal(["Overview", "Administration"], Sections((await client.GetAsync("/api/auth/me")).Body));   // not live yet

        var stale = await owner.PutAsync("/api/menu/layouts/company/draft", new { layout = Payments("Old"), version = 0 });
        Assert.Equal((409, "menu_layout_changed"), (stale.Status, stale.Code));

        Assert.Equal(200, (await owner.PostAsync("/api/menu/layouts/company/publish", new { version = 1 })).Status);
        var me = (await client.GetAsync("/api/auth/me")).Body;
        // The Viewer may see Users but it is hidden on purpose; Audit log sits renamed in the folder; Roles etc. are not placed.
        Assert.Equal(["Payments", MenuCatalog.OtherPagesLabel], Sections(me));
        var folder = me.GetProperty("menu")[0].GetProperty("items")[0];
        Assert.Equal("Who did what", folder.GetProperty("children")[0].GetProperty("label").GetString());
        Assert.DoesNotContain("admin.users", me.GetProperty("menu")[1].GetProperty("items").EnumerateArray().Select(i => i.GetProperty("key").GetString()));

        var bad = await owner.PutAsync("/api/menu/layouts/company/draft", new
        {
            layout = new { sections = new object[] { new { id = "s1", label = "X", items = new object[] {
                new { type = "folder", id = "f1", label = "A", icon = "lucideFolder", items = new object[] {
                    new { type = "folder", id = "f2", label = "B", icon = "lucideFolder", items = Array.Empty<object>() } } } } } }, hidden = Array.Empty<string>() },
            version = 2,
        });
        Assert.Equal((400, "menu_layout_invalid"), (bad.Status, bad.Code));

        await data.EnableModuleAsync(t.A.Id, ErpModules.SidebarDesign, enabled: false);
        Assert.Equal((403, "module_disabled"), ((await owner.GetAsync("/api/menu/catalog")).Status, (await owner.GetAsync("/api/menu/catalog")).Code));
        Assert.Equal(["Payments", MenuCatalog.OtherPagesLabel], Sections((await client.GetAsync("/api/auth/me")).Body));   // the published sidebar stays
    }

    [Fact(DisplayName = "Role sidebar: its members get it, others keep the company's; removing it or deleting the role goes back")]
    public async Task RoleLayout()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.SidebarDesign);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var role = await owner.PostAsync("/api/roles", new { name = "Cashier", permissions = new[] { Permissions.Audit.View } });
        var roleId = role.Body.GetProperty("id").GetGuid();
        var cashier = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "cashier");
        Assert.Equal(204, (await owner.PutAsync($"/api/users/{cashier.Id}/roles", new { roleIds = new[] { roleId } })).Status);
        var other = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "other");
        var cashierClient = await LoginAsync(cashier.Email!);
        var otherClient = await LoginAsync(other.Email!);

        var path = $"/api/menu/layouts/{roleId}";
        Assert.Equal(200, (await owner.PutAsync($"{path}/draft", new { layout = Payments("Cash desk"), version = 0 })).Status);
        var preview = await owner.PostAsync("/api/menu/preview", new { layout = Payments("Cash desk"), roleId });
        Assert.Equal("Cash desk", preview.Body[0].GetProperty("label").GetString());
        Assert.Equal(200, (await owner.PostAsync($"{path}/publish", new { version = 1 })).Status);

        Assert.Equal(["Cash desk", MenuCatalog.OtherPagesLabel], Sections((await cashierClient.GetAsync("/api/auth/me")).Body));
        Assert.Equal(["Overview", "Administration"], Sections((await otherClient.GetAsync("/api/auth/me")).Body));

        var roles = (await owner.GetAsync("/api/menu/catalog")).Body.GetProperty("roles").EnumerateArray().ToList();
        Assert.True(roles.Single(r => r.GetProperty("id").GetGuid() == roleId).GetProperty("hasOwn").GetBoolean());

        Assert.Equal(200, (await owner.DeleteAsync(path)).Status);
        Assert.Equal(["Overview", "Administration"], Sections((await cashierClient.GetAsync("/api/auth/me")).Body));

        // A role with its own sidebar can still be deleted (the sidebar goes with it).
        await owner.PutAsync($"/api/users/{cashier.Id}/roles", new { roleIds = Array.Empty<Guid>() });
        Assert.Equal(200, (await owner.PutAsync($"{path}/draft", new { layout = Payments("Cash desk"), version = 0 })).Status);
        Assert.Equal(204, (await owner.DeleteAsync($"/api/roles/{roleId}")).Status);
    }
}
