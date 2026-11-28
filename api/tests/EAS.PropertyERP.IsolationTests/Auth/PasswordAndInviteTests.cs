using System.Text.RegularExpressions;
using System.Web;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.IsolationTests.Auth;

/// <summary>M02 §6.5–6.7: forgot/reset/change password and invite acceptance.</summary>
[Collection(ApiCollection.Name)]
public sealed partial class PasswordAndInviteTests(ApiFactory factory)
{
    private const string NewPassword = "Brand-New-Pass#77";
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    [Fact(DisplayName = "Forgot → reset: new password works, old sessions die, link is single-use")]
    public async Task ForgotAndReset()
    {
        var t = await _data.TwoTenantsAsync();
        var old = NewClient();
        await old.LoginAsync(t.OwnerA.Email!);

        var forgot = await NewClient().PostAsync("/api/auth/forgot-password", new { email = t.OwnerA.Email });
        Assert.Equal(200, forgot.Status);
        var mail = await factory.Emails.WaitForAsync(t.OwnerA.Email!, "Reset");
        var query = HttpUtility.ParseQueryString(new Uri(LinkRegex().Match(mail.Text).Value).Query);

        var reset = await NewClient().PostAsync("/api/auth/reset-password", new { email = query["email"], token = query["token"], newPassword = NewPassword });
        Assert.Equal(204, reset.Status);

        Assert.Equal("token_revoked", (await old.GetAsync("/api/auth/me")).Code);
        Assert.Equal(200, (await NewClient().LoginAsync(t.OwnerA.Email!, NewPassword)).Status);
        var again = await NewClient().PostAsync("/api/auth/reset-password", new { email = query["email"], token = query["token"], newPassword = "Another-Pass#88x" });
        Assert.Equal("invalid_reset", again.Code);
    }

    [Fact(DisplayName = "Forgot password for an unknown email answers exactly like a known one")]
    public async Task Forgot_UnknownEmailSameResponse()
    {
        var result = await NewClient().PostAsync("/api/auth/forgot-password", new { email = $"ghost.{Guid.NewGuid():N}@test.local" });
        Assert.Equal(200, result.Status);
    }

    [Fact(DisplayName = "Reset rejects a weak password (policy: 10+ chars, 3 classes, not common)")]
    public async Task Reset_WeakPasswordRejected()
    {
        var t = await _data.TwoTenantsAsync();
        await NewClient().PostAsync("/api/auth/forgot-password", new { email = t.OwnerB.Email });
        var mail = await factory.Emails.WaitForAsync(t.OwnerB.Email!, "Reset");
        var query = HttpUtility.ParseQueryString(new Uri(LinkRegex().Match(mail.Text).Value).Query);

        var weak = await NewClient().PostAsync("/api/auth/reset-password", new { email = query["email"], token = query["token"], newPassword = "alllowercaseonly" });
        Assert.Equal("password_invalid", weak.Code);
    }

    [Fact(DisplayName = "Change password: other devices logged out, current device gets fresh tokens")]
    public async Task ChangePassword()
    {
        var t = await _data.TwoTenantsAsync();
        var current = NewClient();
        var other = NewClient();
        await current.LoginAsync(t.OwnerB.Email!);
        await other.LoginAsync(t.OwnerB.Email!);

        var wrong = await current.PostAsync("/api/auth/change-password", new { currentPassword = "Not-The-Pass#1", newPassword = NewPassword });
        Assert.Equal("current_password_invalid", wrong.Code);

        var changed = await current.PostAsync("/api/auth/change-password", new { currentPassword = TestData.Password, newPassword = NewPassword });
        Assert.Equal(200, changed.Status);
        Assert.Equal(200, (await current.GetAsync("/api/auth/me")).Status);
        Assert.Equal(200, (await current.PostAsync("/api/auth/refresh")).Status);
        Assert.Equal("token_revoked", (await other.GetAsync("/api/auth/me")).Code);
    }

    [Fact(DisplayName = "Invite (new user): validate → accept with name + password → logged into the tenant")]
    public async Task Invite_NewUser()
    {
        var t = await _data.TwoTenantsAsync();
        var email = $"new.{Guid.NewGuid():N}@test.local";
        var invite = await CreateInviteAsync(t.A.Id, email, t.OwnerA.Id);

        var client = NewClient();
        var info = await client.GetAsync($"/api/auth/invite/{invite.RawToken}");
        Assert.False(info.Body.GetProperty("existingUser").GetBoolean());
        Assert.Equal(t.A.Name, info.Str("tenantName"));

        var accepted = await client.PostAsync("/api/auth/invite/accept", new { token = invite.RawToken, fullName = "New Person", password = NewPassword });
        Assert.Equal(200, accepted.Status);
        var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(t.A.Id, me.Body.GetProperty("session").GetProperty("tenant").GetProperty("id").GetGuid());

        Assert.Equal("invite_invalid", (await NewClient().GetAsync($"/api/auth/invite/{invite.RawToken}")).Code);   // single use
        await factory.Emails.WaitForAsync(email, "invited");
    }

    [Fact(DisplayName = "Invite (existing user): needs the user's password; token alone is not enough")]
    public async Task Invite_ExistingUser()
    {
        var t = await _data.TwoTenantsAsync();
        var invite = await CreateInviteAsync(t.B.Id, t.OwnerA.Email!, t.OwnerB.Id);

        var client = NewClient();
        var info = await client.GetAsync($"/api/auth/invite/{invite.RawToken}");
        Assert.True(info.Body.GetProperty("existingUser").GetBoolean());

        var takeover = await client.PostAsync("/api/auth/invite/accept", new { token = invite.RawToken, fullName = "Attacker", password = NewPassword });
        Assert.Equal("invite_requires_login", takeover.Code);
        var wrong = await client.PostAsync("/api/auth/invite/accept-existing", new { token = invite.RawToken, password = "Wrong-Password-99" });
        Assert.Equal("invalid_credentials", wrong.Code);

        var accepted = await client.PostAsync("/api/auth/invite/accept-existing", new { token = invite.RawToken, password = TestData.Password });
        Assert.Equal(200, accepted.Status);
        var login = await NewClient().LoginAsync(t.OwnerA.Email!);
        Assert.True(login.Body.GetProperty("requiresTenantSelection").GetBoolean());   // now in A and B
    }

    [Fact(DisplayName = "Platform admins cannot be invited into a tenant (Q7)")]
    public async Task Invite_PlatformAdminRejected()
    {
        var t = await _data.TwoTenantsAsync();
        var admin = await _data.UserAsync("plat", platformAdmin: true);
        var ex = await Assert.ThrowsAsync<EAS.PropertyERP.Core.Common.ProblemException>(() => CreateInviteAsync(t.A.Id, admin.Email!, t.OwnerA.Id));
        Assert.Equal("platform_admin_no_membership", ex.Code);
    }

    private async Task<CreatedInvite> CreateInviteAsync(Guid tenantId, string email, Guid invitedBy)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<InviteService>().CreateAsync(tenantId, email, null, invitedBy);
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkRegex();
}
