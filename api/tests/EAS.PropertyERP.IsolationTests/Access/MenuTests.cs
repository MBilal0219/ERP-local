using System.Text.Json;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>ERP module 02b step 1: the page catalog, the default layout and the sidebar inside /me.</summary>
public sealed class MenuCatalogTests
{
    private static IEnumerable<MenuItemView> Leaves(IEnumerable<MenuSectionView> menu) =>
        menu.SelectMany(s => s.Items).SelectMany(i => i.Children ?? [i]);

    private static IEnumerable<MenuLayoutNode> Nodes(MenuLayout layout) =>
        layout.Sections.SelectMany(s => s.Items).SelectMany(i => (i.Items ?? []).Prepend(i));

    [Fact(DisplayName = "Catalog: keys and routes unique; permissions and operations are real codes")]
    public void Catalog_IsConsistent()
    {
        var pages = MenuCatalog.Pages;
        Assert.Equal(pages.Count, pages.Select(p => p.Key).Distinct().Count());
        Assert.Equal(pages.Count, pages.Select(p => p.Route).Distinct().Count());
        foreach (var p in pages)
        {
            Assert.True(p.Permission is null || Permissions.Exists(p.Permission), $"{p.Key}: unknown permission {p.Permission}");
            Assert.All(p.Operations, o => Assert.True(Permissions.Exists(o), $"{p.Key}: unknown operation {o}"));
            Assert.StartsWith("/app", p.Route);
        }
    }

    [Fact(DisplayName = "Catalog: every permission shows up on some page, as its view right or one of its operations")]
    public void Catalog_CoversEveryPermission()
    {
        var used = MenuCatalog.Pages.SelectMany(p => p.Operations.Prepend(p.Permission)).OfType<string>().ToHashSet();
        var unused = Permissions.All.Select(p => p.Code).Where(c => !used.Contains(c)).ToList();
        Assert.True(unused.Count == 0, "On no page: " + string.Join(", ", unused));
    }

    [Fact(DisplayName = "Default layout places every page once, no deeper than two levels, six items at most per list, own icon each")]
    public void DefaultLayout_IsTodaysSidebar()
    {
        var layout = MenuCatalog.DefaultLayout;
        var keys = Nodes(layout).Where(n => n.Type == MenuLayoutNode.PageType).Select(n => n.Key!).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(MenuCatalog.Pages.Select(p => p.Key).Order(), keys.Order());

        foreach (var section in layout.Sections)
        {
            Assert.True(section.Items.Count <= 6, section.Label);
            foreach (var item in section.Items.Where(i => i.Type == MenuLayoutNode.FolderType))
            {
                Assert.True(item.Items!.Count <= 6, item.Label);
                Assert.All(item.Items, c => Assert.Equal(MenuLayoutNode.PageType, c.Type));   // depth 2: no folder in a folder
            }
        }

        var shown = MenuResolver.Resolve(layout, _ => true).SelectMany(s => s.Items).Select(i => i.Icon).ToList();
        Assert.Equal(shown.Count, shown.Distinct().Count());
    }

    [Fact(DisplayName = "Every icon the catalog or layout names is registered in the client's menu-icons.ts")]
    public void Icons_AreRegisteredInTheClient()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "frontend", "src", "app", "core", "layout", "menu-icons.ts")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var source = File.ReadAllText(Path.Combine(dir.FullName, "frontend", "src", "app", "core", "layout", "menu-icons.ts"));
        var registered = Regex.Matches(source, @"\blucide\w+").Select(m => m.Value).ToHashSet();

        var named = MenuCatalog.Pages.Select(p => p.Icon).Concat(Nodes(MenuCatalog.DefaultLayout).Select(n => n.Icon)).OfType<string>();
        var missing = named.Where(i => !registered.Contains(i)).Distinct().ToList();
        Assert.True(missing.Count == 0, "Not in menu-icons.ts: " + string.Join(", ", missing));
    }

    [Fact(DisplayName = "Resolve: only pages the user may open; empty folders and sections dropped")]
    public void Resolve_FiltersByPermission()
    {
        var menu = MenuResolver.Resolve(MenuCatalog.DefaultLayout, p => p is null || p == Permissions.Vouchers.View);

        // Settings is for everyone (it lists only what each user may open), so Administration stays.
        Assert.Equal(["Overview", "Accounts & finance", "Administration"], menu.Select(s => s.Label));
        Assert.Equal(["Financial transactions", "Cash & bank"], menu[1].Items.Select(i => i.Label));
        Assert.Equal("lucideLandmark", menu[1].Icon);   // the module's icon reaches the client
        Assert.Equal(["dashboard", "accounts.vouchers", "accounts.cheques", "admin.settings"], Leaves(menu).Select(l => l.Key));
    }

    [Fact(DisplayName = "Resolve: pages the layout neither places nor hides go to Other pages; hidden ones and unknown keys do not")]
    public void Resolve_OtherPagesAndHidden()
    {
        var layout = new MenuLayout(
        [
            new("s", "Money", [MenuLayoutNode.ForPage("sales.receivables", "Customer payments"), MenuLayoutNode.ForPage("gone.page")]),
        ], ["sales.settings"]);

        var menu = MenuResolver.Resolve(layout, p => p is null || p == Permissions.Sales.View);

        Assert.Equal(["Money", MenuCatalog.OtherPagesLabel], menu.Select(s => s.Label));
        Assert.Equal("Customer payments", menu[0].Items.Single().Label);
        Assert.Equal(["dashboard", "sales.invoices", "sales.returns", "sales.price-policy", "admin.settings"], menu[1].Items.Select(i => i.Key));   // sales.settings is hidden
    }
}

[Collection(ApiCollection.Name)]
public sealed class MeMenuTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static List<string> Keys(JsonElement me) =>
        me.GetProperty("menu").EnumerateArray()
            .SelectMany(s => s.GetProperty("items").EnumerateArray())
            .SelectMany(i => i.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array ? c.EnumerateArray().ToList() : [i])
            .Select(i => i.GetProperty("key").GetString()!)
            .ToList();

    [Fact(DisplayName = "/me carries the sidebar: a role sees only its pages, the owner every page of the enabled modules, and a role change shows on the next /me")]
    public async Task Me_CarriesTheFilteredMenu()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Products);

        var owner = new AuthClient(factory.CreateApiClient());
        await owner.LoginAsync(t.OwnerA.Email!);
        var ownerKeys = Keys((await owner.GetAsync("/api/auth/me")).Body);
        Assert.Contains("products.items", ownerKeys);
        Assert.Contains("admin.audit", ownerKeys);
        Assert.DoesNotContain("sales.invoices", ownerKeys);   // SALES is off

        var role = await owner.PostAsync("/api/roles", new { name = "Auditor", permissions = new[] { Permissions.Audit.View } });
        var roleId = role.Body.GetProperty("id").GetGuid();
        var member = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "menu");
        Assert.Equal(204, (await owner.PutAsync($"/api/users/{member.Id}/roles", new { roleIds = new[] { roleId } })).Status);

        var client = new AuthClient(factory.CreateApiClient());
        await client.LoginAsync(member.Email!);
        Assert.Equal(["dashboard", "admin.settings", "admin.audit"], Keys((await client.GetAsync("/api/auth/me")).Body));

        await owner.PutAsync($"/api/roles/{roleId}", new { name = "Auditor", permissions = new[] { Permissions.Products.View } });
        var keys = Keys((await client.GetAsync("/api/auth/me")).Body);
        Assert.Contains("products.items", keys);
        Assert.DoesNotContain("admin.audit", keys);
    }
}
