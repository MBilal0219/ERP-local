using System.Text.Json;
using EAS.PropertyERP.Core.Navigation;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Platform;

/// <summary>ERP module 02b step 5: platform sidebar templates and a tenant's company sidebar edited by EAS staff.</summary>
[Collection(ApiCollection.Name)]
public sealed class MenuTemplateTests(ApiFactory factory)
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

    private static object Shop(string label) => new
    {
        sections = new object[] { new { id = "s1", label, items = new object[] { new { type = "page", key = "admin.audit" }, new { type = "page", key = "admin.users" } } } },
        hidden = Array.Empty<string>(),
    };

    [Fact(DisplayName = "Templates: create, edit like the designer, apply to a company's draft, publish live; in use → no delete; tenants refused")]
    public async Task TemplateLifecycle()
    {
        var t = await data.TwoTenantsAsync();
        var platform = await LoginAsync((await data.UserAsync("platform", platformAdmin: true)).Email!);
        var member = await LoginAsync((await data.MemberWithRoleAsync(t.A.Id, "Viewer", "tpl-member")).Email!);
        var name = $"Shop {Guid.NewGuid():N}"[..20];

        var created = await platform.PostAsync("/api/platform/menu-templates", new { name });
        Assert.Equal(200, created.Status);
        var id = created.Body.GetProperty("id").GetGuid();
        Assert.Equal((409, "menu_template_name_taken"), await Status(platform.PostAsync("/api/platform/menu-templates", new { name })));

        // The designer's contract: every catalog page, no roles, a version to save with.
        var catalog = (await platform.GetAsync($"/api/platform/menu-templates/{id}/catalog")).Body;
        Assert.Equal(MenuCatalog.Pages.Count, catalog.GetProperty("pages").GetArrayLength());
        Assert.Equal(0, catalog.GetProperty("roles").GetArrayLength());
        var state = (await platform.GetAsync($"/api/platform/menu-templates/{id}/layouts/company")).Body;
        var saved = await platform.PutAsync($"/api/platform/menu-templates/{id}/layouts/company/draft",
            new { layout = Shop("Shop floor"), version = state.GetProperty("version").GetInt32() });
        Assert.Equal(200, saved.Status);
        Assert.Equal((409, "menu_layout_changed"), await Status(platform.PutAsync($"/api/platform/menu-templates/{id}/layouts/company/draft",
            new { layout = Shop("Old"), version = state.GetProperty("version").GetInt32() })));
        var preview = await platform.PostAsync($"/api/platform/menu-templates/{id}/preview", new { layout = Shop("Shop floor") });
        Assert.Equal("Shop floor", Sections(preview.Body)[0]);

        // Apply to tenant A: its company draft, not live until published.
        var applied = await platform.PostAsync($"/api/platform/tenants/{t.A.Id}/menu/apply-template", new { templateId = id });
        Assert.Equal(200, applied.Status);
        Assert.True(applied.Body.GetProperty("hasDraft").GetBoolean());
        Assert.Equal("Overview", Sections((await member.GetAsync("/api/auth/me")).Body.GetProperty("menu"))[0]);
        var summary = (await platform.GetAsync($"/api/platform/tenants/{t.A.Id}/menu")).Body;
        Assert.Equal(name, summary.GetProperty("fromTemplate").GetString());

        var version = applied.Body.GetProperty("version").GetInt32();
        Assert.Equal(200, (await platform.PostAsync($"/api/platform/tenants/{t.A.Id}/menu/layouts/company/publish", new { version })).Status);
        Assert.Equal("Shop floor", Sections((await member.GetAsync("/api/auth/me")).Body.GetProperty("menu"))[0]);
        Assert.Equal("Shop floor", Sections((await platform.GetAsync($"/api/platform/tenants/{t.A.Id}/menu")).Body.GetProperty("live"))[0]);

        // EAS staff edit even with SIDEBAR_DESIGN off (it limits the tenant's own admins only).
        var tenantCatalog = await platform.GetAsync($"/api/platform/tenants/{t.A.Id}/menu/catalog");
        Assert.Equal(200, tenantCatalog.Status);
        Assert.Equal(0, tenantCatalog.Body.GetProperty("roles").GetArrayLength());

        var list = (await platform.GetAsync("/api/platform/menu-templates")).Body;
        Assert.Equal(1, list.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id).GetProperty("usedBy").GetInt32());
        Assert.Equal((409, "menu_template_in_use"), await Status(platform.DeleteAsync($"/api/platform/menu-templates/{id}")));

        var copy = await platform.PostAsync("/api/platform/menu-templates", new { name = name + " copy", copyOf = id });
        var copyId = copy.Body.GetProperty("id").GetGuid();
        var copyLayout = (await platform.GetAsync($"/api/platform/menu-templates/{copyId}/layouts/company")).Body;
        Assert.Equal("Shop floor", copyLayout.GetProperty("layout").GetProperty("sections")[0].GetProperty("label").GetString());
        Assert.Equal(204, (await platform.DeleteAsync($"/api/platform/menu-templates/{copyId}")).Status);

        // Tenants cannot reach any of it.
        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(403, (await owner.GetAsync("/api/platform/menu-templates")).Status);
        Assert.Equal(404, (await platform.GetAsync($"/api/platform/tenants/{Guid.NewGuid()}/menu")).Status);
    }

    private static async Task<(int, string?)> Status(Task<ApiResult> call)
    {
        var r = await call;
        return (r.Status, r.Code);
    }
}
