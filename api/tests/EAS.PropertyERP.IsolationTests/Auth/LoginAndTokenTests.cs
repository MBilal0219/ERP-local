using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.IsolationTests.Auth;

/// <summary>M02 §10 tests: login paths, pre-auth, refresh rotation/reuse, TokenVersion, lockout.</summary>
[Collection(ApiCollection.Name)]
public sealed class LoginAndTokenTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    [Fact(DisplayName = "Login: 0 memberships → 403 no_active_tenant")]
    public async Task Login_NoMembership()
    {
        var user = await _data.UserAsync("lonely");
        var result = await NewClient().LoginAsync(user.Email!);
        Assert.Equal(403, result.Status);
        Assert.Equal("no_active_tenant", result.Code);
    }

    [Fact(DisplayName = "Login: 1 membership → tokens + refresh cookie")]
    public async Task Login_OneMembership()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        var result = await client.LoginAsync(t.OwnerA.Email!);

        Assert.Equal(200, result.Status);
        Assert.False(result.Body.GetProperty("requiresTenantSelection").GetBoolean());
        Assert.NotNull(result.RefreshCookie);
        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(t.A.Id, me.Body.GetProperty("session").GetProperty("tenant").GetProperty("id").GetGuid());
        Assert.True(me.Body.GetProperty("isOwner").GetBoolean());
        // Owner → implicit all permissions (M03): /me lists the whole catalog of the enabled modules.
        Assert.Equal(EAS.PropertyERP.Core.Security.Permissions.All.Count(p => p.ErpModule is null), me.Body.GetProperty("permissions").GetArrayLength());
    }

    [Fact(DisplayName = "Login: many memberships → tenant choice + pre-auth token, then select-tenant")]
    public async Task Login_ManyMemberships()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        var result = await client.LoginAsync(t.Both.Email!);

        Assert.True(result.Body.GetProperty("requiresTenantSelection").GetBoolean());
        Assert.Equal(2, result.Body.GetProperty("tenants").GetArrayLength());
        Assert.Null(result.RefreshCookie);

        var selected = await client.PostAsync("/api/auth/select-tenant", new { tenantId = t.B.Id }, bearer: result.Str("preAuthToken"));
        Assert.Equal(200, selected.Status);
        Assert.NotNull(selected.RefreshCookie);
    }

    [Fact(DisplayName = "Login: suspended tenant is excluded from choices")]
    public async Task Login_SuspendedTenantExcluded()
    {
        var t = await _data.TwoTenantsAsync();
        await _data.SetTenantStatusAsync(t.B.Id, TenantStatus.Suspended);

        var client = NewClient();
        var result = await client.LoginAsync(t.Both.Email!);
        Assert.False(result.Body.GetProperty("requiresTenantSelection").GetBoolean());   // only A left → direct login
        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(t.A.Id, me.Body.GetProperty("session").GetProperty("tenant").GetProperty("id").GetGuid());

        var owner = await NewClient().LoginAsync(t.OwnerB.Email!);
        Assert.Equal("no_active_tenant", owner.Code);
    }

    [Fact(DisplayName = "Login: platform admin gets a platform session")]
    public async Task Login_PlatformAdmin()
    {
        var admin = await _data.UserAsync("plat", platformAdmin: true);
        var client = NewClient();
        await client.LoginAsync(admin.Email!);
        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal("platform", me.Body.GetProperty("session").GetProperty("type").GetString());
    }

    [Fact(DisplayName = "Wrong password and unknown email return the same error")]
    public async Task Login_UniformErrors()
    {
        var t = await _data.TwoTenantsAsync();
        var wrong = await NewClient().LoginAsync(t.OwnerA.Email!, "Wrong-Password-99");
        var unknown = await NewClient().LoginAsync($"nobody.{Guid.NewGuid():N}@test.local", "Wrong-Password-99");
        Assert.Equal(401, wrong.Status);
        Assert.Equal(401, unknown.Status);
        Assert.Equal(wrong.Code, unknown.Code);
        Assert.Equal(wrong.Body.GetProperty("title").GetString(), unknown.Body.GetProperty("title").GetString());
    }

    [Fact(DisplayName = "Lockout after 5 failures (correct password then rejected)")]
    public async Task Login_LockoutAfterFiveFailures()
    {
        var t = await _data.TwoTenantsAsync();
        for (var i = 0; i < 5; i++) await NewClient().LoginAsync(t.OwnerA.Email!, "Wrong-Password-99");
        var result = await NewClient().LoginAsync(t.OwnerA.Email!);
        Assert.Equal(401, result.Status);
        Assert.Equal("invalid_credentials", result.Code);
    }

    [Fact(DisplayName = "Pre-auth token rejected everywhere except select-tenant")]
    public async Task PreAuth_RejectedElsewhere()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        var pre = (await client.LoginAsync(t.Both.Email!)).Str("preAuthToken");

        Assert.Equal(401, (await client.GetAsync("/api/auth/me", bearer: pre)).Status);
        Assert.Equal(401, (await client.PostAsync("/api/auth/switch-tenant", new { tenantId = t.A.Id }, bearer: pre)).Status);
        Assert.Equal(401, (await client.PostAsync("/api/auth/logout", bearer: pre)).Status);
        Assert.Equal(401, (await client.GetAsync("/api/test-probe", bearer: pre)).Status);
    }

    [Fact(DisplayName = "select-tenant refuses a tenant the user is not a member of")]
    public async Task SelectTenant_NotMember()
    {
        var t = await _data.TwoTenantsAsync();
        var other = await _data.TenantAsync("Other", t.OwnerA.Id);
        var client = NewClient();
        var pre = (await client.LoginAsync(t.Both.Email!)).Str("preAuthToken");
        var result = await client.PostAsync("/api/auth/select-tenant", new { tenantId = other.Id }, bearer: pre);
        Assert.Equal(403, result.Status);
        Assert.Equal("tenant_not_available", result.Code);
    }

    [Fact(DisplayName = "Refresh rotates the token; reuse within grace → refresh_race (session kept)")]
    public async Task Refresh_RotationAndRace()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        await client.LoginAsync(t.OwnerA.Email!);
        var first = client.RefreshCookie!;

        factory.Clock.Frozen = DateTimeOffset.UtcNow;   // rotation and reuse happen at the same instant
        try
        {
            var rotated = await client.PostAsync("/api/auth/refresh");
            Assert.Equal(200, rotated.Status);
            Assert.NotEqual(first, client.RefreshCookie);
            var second = client.RefreshCookie!;

            client.RefreshCookie = first;   // another tab still holding the old cookie
            var race = await client.PostAsync("/api/auth/refresh");
            Assert.Equal("refresh_race", race.Code);

            client.RefreshCookie = second;  // the session survived
            Assert.Equal(200, (await client.PostAsync("/api/auth/refresh")).Status);
        }
        finally
        {
            factory.Clock.Frozen = null;
        }
    }

    [Fact(DisplayName = "Refresh reuse after the grace window revokes the whole session (theft detection)")]
    public async Task Refresh_ReuseRevokesFamily()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        await client.LoginAsync(t.OwnerA.Email!);
        var stolen = client.RefreshCookie!;
        await client.PostAsync("/api/auth/refresh");
        var legit = client.RefreshCookie!;
        var access = client.AccessToken!;

        factory.Clock.Offset = TimeSpan.FromSeconds(11);   // past the 10 s grace window
        ApiResult reuse;
        try
        {
            client.RefreshCookie = stolen;
            reuse = await client.PostAsync("/api/auth/refresh");
        }
        finally
        {
            factory.Clock.Offset = TimeSpan.Zero;
        }
        Assert.Equal("token_reused", reuse.Code);

        client.RefreshCookie = legit;
        Assert.Equal(401, (await client.PostAsync("/api/auth/refresh")).Status);
        Assert.Equal("session_revoked", (await client.GetAsync("/api/auth/me", bearer: access)).Code);

        await using var db = TestDatabase.CreateContext(null, platform: true);
        Assert.True(await db.PlatformAuditLogs.AnyAsync() || await db.AuditLogs.AnyAsync(a => a.Action == "auth.refresh.reuse_detected"));
    }

    [Fact(DisplayName = "TokenVersion bump (logout-all) invalidates access and refresh tokens on every device")]
    public async Task LogoutAll_BumpsTokenVersion()
    {
        var t = await _data.TwoTenantsAsync();
        var laptop = NewClient();
        var phone = NewClient();
        await laptop.LoginAsync(t.OwnerA.Email!);
        await phone.LoginAsync(t.OwnerA.Email!);

        Assert.Equal(204, (await laptop.PostAsync("/api/auth/logout-all")).Status);

        Assert.Equal("token_revoked", (await phone.GetAsync("/api/auth/me")).Code);
        Assert.Equal(401, (await phone.PostAsync("/api/auth/refresh")).Status);
    }

    [Fact(DisplayName = "Logout revokes only the current session")]
    public async Task Logout_SingleSession()
    {
        var t = await _data.TwoTenantsAsync();
        var laptop = NewClient();
        var phone = NewClient();
        await laptop.LoginAsync(t.OwnerA.Email!);
        await phone.LoginAsync(t.OwnerA.Email!);
        var laptopAccess = laptop.AccessToken!;

        Assert.Equal(204, (await laptop.PostAsync("/api/auth/logout")).Status);
        Assert.Equal("session_revoked", (await laptop.GetAsync("/api/auth/me", bearer: laptopAccess)).Code);
        Assert.Equal(200, (await phone.GetAsync("/api/auth/me")).Status);
    }

    [Fact(DisplayName = "Refresh with a foreign Origin header is rejected")]
    public async Task Refresh_ForeignOriginRejected()
    {
        var t = await _data.TwoTenantsAsync();
        var client = NewClient();
        await client.LoginAsync(t.OwnerA.Email!);
        var result = await client.PostAsync("/api/auth/refresh", headers: new Dictionary<string, string> { ["Origin"] = "https://evil.example" });
        Assert.Equal(403, result.Status);
        Assert.Equal("origin_rejected", result.Code);
    }

    [Fact(DisplayName = "Login success is audited in the tenant's AuditLog")]
    public async Task Login_IsAudited()
    {
        var t = await _data.TwoTenantsAsync();
        await NewClient().LoginAsync(t.OwnerA.Email!);
        await using var db = TestDatabase.CreateContext(t.A.Id);
        Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "auth.login.success" && a.UserId == t.OwnerA.Id));
    }
}
