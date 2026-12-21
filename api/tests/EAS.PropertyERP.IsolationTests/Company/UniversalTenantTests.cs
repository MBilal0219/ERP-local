using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.IsolationTests.Harness;
using EAS.PropertyERP.Modules.Company.ModuleSwitches;
using EAS.PropertyERP.Modules.Platform.UniversalTenant;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.IsolationTests.Company;

/// <summary>The universal (EAS testing) tenant: every module, new modules arrive there first, client tenants untouched.</summary>
[Collection(ApiCollection.Name)]
public sealed class UniversalTenantTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private static readonly string[] Available = ErpModules.All.Where(m => m.IsAvailable).Select(m => m.Code).ToArray();

    private async Task<AuthClient> LoginAsync(string email, string password = TestData.Password)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email, password)).Status);
        return client;
    }

    private static HashSet<string> Enabled(ApiResult modules) =>
        modules.Body.EnumerateArray().Where(m => m.GetProperty("isEnabled").GetBoolean()).Select(m => m.GetProperty("code").GetString()!).ToHashSet();

    private async Task<IReadOnlyList<string>> SyncAsync(Guid tenantId)
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetPlatform(Guid.Empty);
        return await scope.ServiceProvider.GetRequiredService<ModuleSwitchService>().EnableAvailableAsync(tenantId, onlyUndecided: true);
    }

    [Fact(DisplayName = "Which modules switch on: everything available; undecided only keeps a hand-made 'off' (and what needs it)")]
    public void ToSwitchOn()
    {
        Assert.Equal(Available.ToHashSet(), ErpModules.ToSwitchOn(new Dictionary<string, bool>(), onlyUndecided: false).ToHashSet());

        var rows = new Dictionary<string, bool> { [ErpModules.SidebarDesign] = false, [ErpModules.Accounts] = true };
        Assert.DoesNotContain(ErpModules.SidebarDesign, ErpModules.ToSwitchOn(rows, onlyUndecided: true));
        Assert.Contains(ErpModules.SidebarDesign, ErpModules.ToSwitchOn(rows, onlyUndecided: false));
        Assert.DoesNotContain(ErpModules.Accounts, ErpModules.ToSwitchOn(rows, onlyUndecided: false));   // already on
        Assert.DoesNotContain(ErpModules.Production, ErpModules.ToSwitchOn(rows, onlyUndecided: false)); // not available yet
    }

    [Fact(DisplayName = "Super admin turns 'receives new modules' on: every module now, a hand-made off sticks on sync; other tenant and tenant tokens untouched")]
    public async Task ReceivesNewModules()
    {
        var t = await data.TwoTenantsAsync();
        var admin = await LoginAsync((await data.UserAsync("platform", platformAdmin: true)).Email!);
        var path = $"/api/platform/tenants/{t.A.Id}/receives-new-modules";

        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal(403, (await owner.PutAsync(path, new { enabled = true })).Status);

        var on = await admin.PutAsync(path, new { enabled = true });
        Assert.Equal(200, on.Status);
        Assert.Equal(Available.ToHashSet(), Enabled(on));
        Assert.True((await admin.GetAsync($"/api/platform/tenants/{t.A.Id}")).Body.GetProperty("receivesNewModules").GetBoolean());
        Assert.Equal(200, (await owner.GetAsync("/api/products")).Status);   // PRODUCTS reached the tenant's own screens

        Assert.DoesNotContain(ErpModules.SidebarDesign, Enabled(await admin.GetAsync($"/api/platform/tenants/{t.B.Id}/modules")));

        await data.EnableModuleAsync(t.A.Id, ErpModules.SidebarDesign, enabled: false);
        Assert.Empty(await SyncAsync(t.A.Id));
        Assert.DoesNotContain(ErpModules.SidebarDesign, Enabled(await admin.GetAsync($"/api/platform/tenants/{t.A.Id}/modules")));

        Assert.Equal(200, (await admin.PutAsync(path, new { enabled = false })).Status);
        Assert.False((await admin.GetAsync($"/api/platform/tenants/{t.A.Id}")).Body.GetProperty("receivesNewModules").GetBoolean());
    }

    [Fact(DisplayName = "Seed: universal tenant with every module; its owner signs in at once; running it again changes nothing")]
    public async Task Seed()
    {
        await data.UserAsync("platform", platformAdmin: true);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var options = new UniversalTenantOptions
        {
            Email = $"maint.{suffix}@test.local", Password = "Maint@12345", Code = $"universal-{suffix}",
            Name = $"Universal {suffix}", OrganizationName = $"EAS internal {suffix}",
        };

        Assert.Contains("created", await UniversalTenantSeeder.EnsureAsync(factory.Services, options));
        Assert.Contains("already exists", await UniversalTenantSeeder.EnsureAsync(factory.Services, options));

        var owner = await LoginAsync(options.Email, options.Password);
        Assert.NotNull(owner.AccessToken);   // no forced password change
        var me = await owner.GetAsync("/api/auth/me");
        Assert.Equal(200, me.Status);
        Assert.Equal(Available.ToHashSet(), me.Body.GetProperty("modules").EnumerateArray().Select(x => x.GetString()!).ToHashSet());
    }
}
