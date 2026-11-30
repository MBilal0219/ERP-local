using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Auth;

/// <summary>D11 (M02 §6.7a): a password typed by an administrator forces the user to choose their own before any session.</summary>
[Collection(ApiCollection.Name)]
public sealed class AdminSetPasswordTests(ApiFactory factory)
{
    private const string Given = "Given-By-Admin#1";
    private const string Own = "My-Own-Secret#2";
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static string Email() => $"new.{Guid.NewGuid():N}@test.local";

    [Fact(DisplayName = "Owner creates an account → login gives no session, only a change token; own password → signed in")]
    public async Task FullFlow()
    {
        var t = await data.TwoTenantsAsync();
        var roles = await data.SystemRolesAsync(t.A.Id);
        var owner = await LoginAsync(t.OwnerA.Email!);
        var email = Email();
        var created = await owner.PostAsync("/api/users", new { email, fullName = "New Person", password = Given, roleIds = new[] { roles[SystemRoles.Viewer].Id } });
        Assert.Equal(201, created.Status);

        var client = new AuthClient(factory.CreateApiClient());
        var login = await client.LoginAsync(email, Given);
        Assert.Equal(200, login.Status);
        Assert.True(login.Body.GetProperty("requiresPasswordChange").GetBoolean());
        Assert.Null(login.RefreshCookie);
        Assert.Null(client.AccessToken);
        var token = login.Str("changeToken");

        foreach (var path in new[] { "/api/auth/me", "/api/users", "/api/auth/sessions" })
            Assert.Equal((401, "password_change_required"), ((await client.GetAsync(path, bearer: token)) is var r ? (r.Status, r.Code!) : default));
        Assert.Equal("password_unchanged", (await client.PostAsync("/api/auth/password/first-change", new { newPassword = Given }, bearer: token)).Code);
        Assert.Equal(400, (await client.PostAsync("/api/auth/password/first-change", new { newPassword = "short" }, bearer: token)).Status);

        var changed = await client.PostAsync("/api/auth/password/first-change", new { newPassword = Own }, bearer: token);
        Assert.Equal(200, changed.Status);
        Assert.NotNull(changed.RefreshCookie);
        Assert.Equal(200, (await client.GetAsync("/api/users")).Status);

        // The token is spent, the given password is dead, the own one works without a change.
        Assert.Equal(401, (await client.PostAsync("/api/auth/password/first-change", new { newPassword = "Another-One#3" }, bearer: token)).Status);
        Assert.Equal(401, (await new AuthClient(factory.CreateApiClient()).LoginAsync(email, Given)).Status);
        Assert.False((await new AuthClient(factory.CreateApiClient()).LoginAsync(email, Own)).Body.GetProperty("requiresPasswordChange").GetBoolean());

        var audit = (await owner.GetAsync("/api/audit?action=user.password.set_by_admin")).Body.GetProperty("items");
        Assert.Equal(1, audit.GetArrayLength());
        Assert.DoesNotContain(Given, audit[0].GetRawText());
    }

    [Fact(DisplayName = "Existing login is refused; weak password leaves nothing behind; Users.Manage needed")]
    public async Task Rules()
    {
        var t = await data.TwoTenantsAsync();
        var owner = await LoginAsync(t.OwnerA.Email!);
        Assert.Equal("password_set_not_allowed", (await owner.PostAsync("/api/users", new { email = t.OwnerB.Email, fullName = "X", password = Given })).Code);

        var email = Email();
        Assert.Equal("password_invalid", (await owner.PostAsync("/api/users", new { email, fullName = "X", password = "aaaaaaaaaaaa" })).Code);
        Assert.Equal(201, (await owner.PostAsync("/api/users", new { email, fullName = "X", password = Given })).Status);

        var viewer = await data.MemberWithRoleAsync(t.A.Id, SystemRoles.Viewer);
        Assert.Equal(403, (await (await LoginAsync(viewer.Email!)).PostAsync("/api/users", new { email = Email(), fullName = "X", password = Given })).Status);
    }

    [Fact(DisplayName = "Super admin creates a tenant with the owner's password: owner signs in after changing it; no invitation")]
    public async Task Provisioning()
    {
        var t = await data.TwoTenantsAsync();
        var admin = await data.UserAsync("platform", platformAdmin: true);
        var platform = await LoginAsync(admin.Email!);
        var email = Email();
        var created = await platform.PostAsync("/api/platform/tenants", new
        {
            organizationId = t.A.OrganizationId, name = "Brass Co", code = $"b-{Guid.NewGuid():N}"[..20], ownerEmail = email, ownerFullName = "Owner", ownerPassword = Given,
        });
        Assert.Equal(201, created.Status);
        Assert.Equal("Active", created.Body.GetProperty("owner").GetProperty("status").GetString());

        var client = new AuthClient(factory.CreateApiClient());
        var token = (await client.LoginAsync(email, Given)).Str("changeToken");
        Assert.Equal(200, (await client.PostAsync("/api/auth/password/first-change", new { newPassword = Own }, bearer: token)).Status);
        var me = await client.GetAsync("/api/auth/me");
        Assert.True(me.Body.GetProperty("isOwner").GetBoolean());
        Assert.Equal(1, me.Body.GetProperty("branches").GetArrayLength());
        // ACCOUNTS is on by default, so the chart is ready on day one.
        Assert.Equal(200, (await client.GetAsync("/api/accounts/chart")).Status);
    }
}
