using EAS.PropertyERP.Core.Security;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>M03 §9 tests: permission enforcement, owner implicit-all, cache invalidation, per-tenant roles.</summary>
[Collection(ApiCollection.Name)]
public sealed class PermissionTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    [Fact(DisplayName = "User without Users.Manage → 403 on invite (Viewer can still list users)")]
    public async Task Viewer_CannotInvite()
    {
        var t = await _data.TwoTenantsAsync();
        var viewer = await _data.MemberWithRoleAsync(t.A.Id, "Viewer", "viewer");
        var client = NewClient();
        await client.LoginAsync(viewer.Email!);

        Assert.Equal(200, (await client.GetAsync("/api/users")).Status);
        var invite = await client.PostAsync("/api/users/invite", new { email = $"x.{Guid.NewGuid():N}@test.local" });
        Assert.Equal(403, invite.Status);
    }

    [Fact(DisplayName = "Member without any role → 403 everywhere; /me lists no permissions")]
    public async Task NoRole_DeniedEverywhere()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        var pre = (await client.LoginAsync(t.Both.Email!)).Str("preAuthToken");
        await client.PostAsync("/api/auth/select-tenant", new { tenantId = t.A.Id }, bearer: pre);

        Assert.Equal(0, (await client.GetAsync("/api/auth/me")).Body.GetProperty("permissions").GetArrayLength());
        foreach (var path in new[] { "/api/users", "/api/roles", "/api/permissions", "/api/audit" })
            Assert.Equal(403, (await client.GetAsync(path)).Status);
    }

    [Fact(DisplayName = "Owner passes every permission check (/me lists the whole catalog of the enabled modules)")]
    public async Task Owner_HasEverything()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        await client.LoginAsync(t.OwnerA.Email!);

        var perms = (await client.GetAsync("/api/auth/me")).Body.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToHashSet();
        Assert.True(Permissions.All.Where(p => p.ErpModule is null).All(p => perms.Contains(p.Code)));
        Assert.DoesNotContain(Permissions.All, p => p.ErpModule is not null && perms.Contains(p.Code));   // no module is on
        foreach (var path in new[] { "/api/users", "/api/roles", "/api/permissions", "/api/audit" })
            Assert.Equal(200, (await client.GetAsync(path)).Status);
    }

    [Fact(DisplayName = "Role permission change is reflected on the very next request (cache invalidated)")]
    public async Task RoleChange_ReflectedImmediately()
    {
        var t = await _data.TwoTenantsAsync();
        var owner = NewClient();
        await owner.LoginAsync(t.OwnerA.Email!);
        var role = await owner.PostAsync("/api/roles", new { name = "Auditor", permissions = new[] { Permissions.Audit.View } });
        var roleId = role.Body.GetProperty("id").GetGuid();

        var member = await _data.MemberWithRoleAsync(t.A.Id, "Viewer", "auditor");
        Assert.Equal(204, (await owner.PutAsync($"/api/users/{member.Id}/roles", new { roleIds = new[] { roleId } })).Status);
        var client = NewClient();
        await client.LoginAsync(member.Email!);
        Assert.Equal(200, (await client.GetAsync("/api/audit")).Status);
        Assert.Equal(403, (await client.GetAsync("/api/users")).Status);

        await owner.PutAsync($"/api/roles/{roleId}", new { name = "Auditor", permissions = new[] { Permissions.Users.View } });
        Assert.Equal(403, (await client.GetAsync("/api/audit")).Status);
        Assert.Equal(200, (await client.GetAsync("/api/users")).Status);
    }

    [Fact(DisplayName = "Same role name in Tenant A and B with different permissions → independent")]
    public async Task SameRoleName_IndependentPerTenant()
    {
        var t = await _data.TwoTenantsAsync();
        var a = NewClient();
        var b = NewClient();
        await a.LoginAsync(t.OwnerA.Email!);
        await b.LoginAsync(t.OwnerB.Email!);

        var roleA = (await a.PostAsync("/api/roles", new { name = "Accountant", permissions = new[] { Permissions.Users.View } })).Body.GetProperty("id").GetGuid();
        var roleB = (await b.PostAsync("/api/roles", new { name = "Accountant", permissions = new[] { Permissions.Audit.View } })).Body.GetProperty("id").GetGuid();
        Assert.NotEqual(roleA, roleB);

        var gotA = await a.GetAsync($"/api/roles/{roleA}");
        Assert.Equal([Permissions.Users.View], gotA.Body.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()!).ToArray());
        var gotB = await b.GetAsync($"/api/roles/{roleB}");
        Assert.Equal([Permissions.Audit.View], gotB.Body.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()!).ToArray());

        var member = await _data.MemberWithRoleAsync(t.A.Id, "Viewer");
        var crossTenant = await a.PutAsync($"/api/users/{member.Id}/roles", new { roleIds = new[] { roleB } });
        Assert.Equal("role_invalid", crossTenant.Code);   // B's role is invisible to A
    }

    [Fact(DisplayName = "Platform token cannot use tenant permission endpoints")]
    public async Task Platform_CannotUseTenantEndpoints()
    {
        var admin = await _data.UserAsync("plat", platformAdmin: true);
        var client = NewClient();
        await client.LoginAsync(admin.Email!);
        Assert.Equal(403, (await client.GetAsync("/api/users")).Status);
    }
}
