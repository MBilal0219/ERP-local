using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>ERP module 02b step 4: applying one person's changes to a layout.</summary>
public sealed class UserMenuChangesTests
{
    private static readonly MenuLayout Layout = new(
    [
        new("s1", "Main", [MenuLayoutNode.ForPage("admin.users"), MenuLayoutNode.ForFolder("f1", "Money", "lucideFolder", [MenuLayoutNode.ForPage("admin.audit")])]),
        new("s2", "More", [MenuLayoutNode.ForPage("admin.roles")]),
    ], ["admin.branches"]);

    private static List<string?> Keys(MenuLayout l, string sectionId) =>
        l.Sections.Single(s => s.Id == sectionId).Items.SelectMany(n => n.Type == MenuLayoutNode.FolderType ? n.Items! : [n]).Select(n => n.Key).ToList();

    [Fact(DisplayName = "User changes: hide leaves the sidebar, add moves to a section or folder, a missing place = unplaced")]
    public void Apply()
    {
        var result = new UserMenuChanges(["admin.users"], [new("admin.roles", "f1"), new("admin.branches", "gone")]).ApplyTo(Layout);
        Assert.Equal(["admin.audit", "admin.roles"], Keys(result, "s1"));
        Assert.Empty(Keys(result, "s2"));
        Assert.Contains("admin.users", result.Hidden);
        Assert.DoesNotContain("admin.branches", result.Hidden);   // unplaced and not hidden → Other pages
        Assert.Same(Layout, UserMenuChanges.None.ApplyTo(Layout));
    }

    [Fact(DisplayName = "User changes: unknown pages and a page listed twice are refused")]
    public void Problems()
    {
        Assert.NotNull(new UserMenuChanges(["nope"], []).Problem());
        Assert.NotNull(new UserMenuChanges(["admin.users"], [new("admin.users", null)]).Problem());
        Assert.Null(new UserMenuChanges(["admin.users"], [new("admin.audit", "s1")]).Problem());
        var back = UserMenuChanges.Deserialize(UserMenuChanges.Serialize(new UserMenuChanges(["admin.users"], [new("admin.audit", null)])));
        Assert.Equal("admin.audit", back.Add.Single().Key);
        Assert.Empty(UserMenuChanges.Deserialize("not json").Hide);
    }
}

/// <summary>ERP module 02b step 4: one person's sidebar through the API.</summary>
[Collection(ApiCollection.Name)]
public sealed class UserMenuTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static List<string> Sections(JsonElement menu) =>
        menu.EnumerateArray().Select(s => s.GetProperty("label").GetString()!).ToList();

    private static List<string> KeysOf(JsonElement menu, string section) =>
        menu.EnumerateArray().Single(s => s.GetProperty("label").GetString() == section).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("key").GetString()!).ToList();

    [Fact(DisplayName = "User sidebar: hide and add for one person only, Sidebar from a role, reset; owner and bad input refused")]
    public async Task HideAddAndSidebarFrom()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.SidebarDesign);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var ali = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "ali");
        var bilal = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "bilal");
        var aliClient = await LoginAsync(ali.Email!);
        var bilalClient = await LoginAsync(bilal.Email!);
        var bilalBefore = (await bilalClient.GetAsync("/api/auth/me")).Body.GetProperty("menu").GetRawText();

        var start = (await owner.GetAsync($"/api/users/{ali.Id}/menu")).Body;
        Assert.Equal(JsonValueKind.Null, start.GetProperty("menuRoleId").ValueKind);
        var overviewId = start.GetProperty("base").GetProperty("sections")[0].GetProperty("id").GetString();
        Assert.Contains(start.GetProperty("pages").EnumerateArray(), p => p.GetProperty("key").GetString() == "admin.audit");

        // Ali: Audit log hidden, Users moved into Overview.
        var set = await owner.PutAsync($"/api/users/{ali.Id}/menu", new
        {
            hide = new[] { "admin.audit" },
            add = new[] { new { key = "admin.users", under = overviewId } },
        });
        Assert.Equal(200, set.Status);
        var aliMenu = (await aliClient.GetAsync("/api/auth/me")).Body.GetProperty("menu");
        Assert.Contains("admin.users", KeysOf(aliMenu, "Overview"));
        Assert.DoesNotContain("admin.audit", aliMenu.EnumerateArray().SelectMany(s => s.GetProperty("items").EnumerateArray()).Select(i => i.GetProperty("key").GetString()));
        Assert.Equal(aliMenu.GetRawText(), set.Body.GetProperty("result").GetRawText());
        // Hidden is not forbidden: search (Ctrl+K) still lists the page.
        Assert.Contains((await aliClient.GetAsync("/api/auth/me")).Body.GetProperty("menuHidden").EnumerateArray(), i => i.GetProperty("key").GetString() == "admin.audit");
        Assert.Equal(bilalBefore, (await bilalClient.GetAsync("/api/auth/me")).Body.GetProperty("menu").GetRawText());   // only Ali

        // The designer's preview as Ali includes his changes.
        var preview = await owner.PostAsync("/api/menu/preview", new { layout = MenuCatalog.DefaultLayout, userId = ali.Id });
        Assert.Contains("admin.users", KeysOf(preview.Body, "Overview"));

        // Sidebar from: Ali also gets a Cashier role with its own sidebar; by default it wins, picking Viewer brings back the company's.
        var role = await owner.PostAsync("/api/roles", new { name = "Cashier", permissions = new[] { Permissions.Audit.View } });
        var cashierId = role.Body.GetProperty("id").GetGuid();
        var viewerId = start.GetProperty("roles")[0].GetProperty("id").GetGuid();
        Assert.Equal(204, (await owner.PutAsync($"/api/users/{ali.Id}/roles", new { roleIds = new[] { viewerId, cashierId } })).Status);
        var cashDesk = new { sections = new object[] { new { id = "c1", label = "Cash desk", items = new object[] { new { type = "page", key = "admin.audit" } } } }, hidden = Array.Empty<string>() };
        Assert.Equal(200, (await owner.PutAsync($"/api/menu/layouts/{cashierId}/draft", new { layout = cashDesk, version = 0 })).Status);
        Assert.Equal(200, (await owner.PostAsync($"/api/menu/layouts/{cashierId}/publish", new { version = 1 })).Status);
        Assert.Equal(200, (await owner.PutAsync($"/api/users/{ali.Id}/menu", new { hide = Array.Empty<string>() })).Status);
        Assert.Equal("Cash desk", Sections((await aliClient.GetAsync("/api/auth/me")).Body.GetProperty("menu"))[0]);

        var pick = await owner.PutAsync($"/api/users/{ali.Id}/menu", new { menuRoleId = viewerId });
        Assert.Equal(200, pick.Status);
        Assert.Equal(JsonValueKind.Null, pick.Body.GetProperty("baseRoleId").ValueKind);
        Assert.Equal("Overview", Sections((await aliClient.GetAsync("/api/auth/me")).Body.GetProperty("menu"))[0]);

        // Reset to role: nothing picked, nothing changed.
        Assert.Equal(200, (await owner.PutAsync($"/api/users/{ali.Id}/menu", new { })).Status);
        Assert.Equal("Cash desk", Sections((await aliClient.GetAsync("/api/auth/me")).Body.GetProperty("menu"))[0]);

        var notHisRole = await owner.PutAsync($"/api/users/{bilal.Id}/menu", new { menuRoleId = cashierId });
        Assert.Equal((400, "role_invalid"), (notHisRole.Status, notHisRole.Code));
        var unknown = await owner.PutAsync($"/api/users/{bilal.Id}/menu", new { hide = new[] { "nope" } });
        Assert.Equal((400, "menu_layout_invalid"), (unknown.Status, unknown.Code));
        var ownerSelf = await owner.PutAsync($"/api/users/{t.OwnerA.Id}/menu", new { hide = new[] { "admin.audit" } });
        Assert.Equal((400, "owner_roles_locked"), (ownerSelf.Status, ownerSelf.Code));
        Assert.Equal(403, (await bilalClient.GetAsync($"/api/users/{ali.Id}/menu")).Status);   // needs Users.Manage

        // Removing the person takes their sidebar settings with them.
        await owner.PutAsync($"/api/users/{ali.Id}/menu", new { hide = new[] { "admin.audit" } });
        Assert.Equal(204, (await owner.DeleteAsync($"/api/users/{ali.Id}")).Status);
    }
}
