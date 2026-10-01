using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.IsolationTests.Access;

/// <summary>M03 §6 rules: system roles, assigned roles, owner protections, MaxUsers, deactivation, audit.</summary>
[Collection(ApiCollection.Name)]
public sealed class UserAndRoleRuleTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    private async Task<(TwoTenants T, AuthClient Owner, IReadOnlyDictionary<string, EAS.PropertyERP.Core.Access.Role> Roles)> OwnerOfAAsync()
    {
        var t = await _data.TwoTenantsAsync();
        var roles = await _data.SystemRolesAsync(t.A.Id);
        var owner = NewClient();
        await owner.LoginAsync(t.OwnerA.Email!);
        return (t, owner, roles);
    }

    [Fact(DisplayName = "Cannot delete a system role or an assigned role; system names locked; Owner role not editable")]
    public async Task RoleRules()
    {
        var (t, owner, roles) = await OwnerOfAAsync();

        Assert.Equal("system_role_locked", (await owner.DeleteAsync($"/api/roles/{roles["Admin"].Id}")).Code);
        Assert.Equal("system_role_locked", (await owner.PutAsync($"/api/roles/{roles["Admin"].Id}", new { name = "Boss", permissions = Array.Empty<string>() })).Code);
        Assert.Equal("owner_role_locked", (await owner.PutAsync($"/api/roles/{roles["Owner"].Id}", new { name = "Owner", permissions = Array.Empty<string>() })).Code);
        Assert.Equal(200, (await owner.PutAsync($"/api/roles/{roles["Viewer"].Id}", new { name = "Viewer", permissions = new[] { "Users.View" } })).Status);

        var custom = (await owner.PostAsync("/api/roles", new { name = "Clerk", permissions = new[] { "Users.View" } })).Body.GetProperty("id").GetGuid();
        Assert.Equal("role_name_taken", (await owner.PostAsync("/api/roles", new { name = "clerk" })).Code);
        var member = await _data.MemberWithRoleAsync(t.A.Id, "Viewer");
        await owner.PutAsync($"/api/users/{member.Id}/roles", new { roleIds = new[] { custom } });
        Assert.Equal("role_in_use", (await owner.DeleteAsync($"/api/roles/{custom}")).Code);

        await owner.PutAsync($"/api/users/{member.Id}/roles", new { roleIds = Array.Empty<Guid>() });
        Assert.Equal(204, (await owner.DeleteAsync($"/api/roles/{custom}")).Status);
        Assert.Equal("permission_unknown", (await owner.PostAsync("/api/roles", new { name = "X", permissions = new[] { "Nope.Do" } })).Code);
    }

    [Fact(DisplayName = "Owner protections: cannot deactivate owner or yourself; owner roles locked; Owner role not assignable")]
    public async Task OwnerProtections()
    {
        var (t, owner, roles) = await OwnerOfAAsync();
        var admin = await _data.MemberWithRoleAsync(t.A.Id, "Admin", "admin");
        var adminClient = NewClient();
        await adminClient.LoginAsync(admin.Email!);

        Assert.Equal("cannot_deactivate_owner", (await adminClient.PostAsync($"/api/users/{t.OwnerA.Id}/deactivate")).Code);
        Assert.Equal("cannot_deactivate_self", (await adminClient.PostAsync($"/api/users/{admin.Id}/deactivate")).Code);
        Assert.Equal("owner_roles_locked", (await adminClient.PutAsync($"/api/users/{t.OwnerA.Id}/roles", new { roleIds = new[] { roles["Viewer"].Id } })).Code);
        Assert.Equal("role_invalid", (await owner.PutAsync($"/api/users/{admin.Id}/roles", new { roleIds = new[] { roles["Owner"].Id } })).Code);
    }

    [Fact(DisplayName = "Deactivate: user's next request is rejected; reactivate restores access")]
    public async Task DeactivateAndReactivate()
    {
        var (t, owner, _) = await OwnerOfAAsync();
        var member = await _data.MemberWithRoleAsync(t.A.Id, "Viewer");
        var client = NewClient();
        await client.LoginAsync(member.Email!);
        Assert.Equal(200, (await client.GetAsync("/api/users")).Status);

        Assert.Equal(204, (await owner.PostAsync($"/api/users/{member.Id}/deactivate")).Status);
        Assert.Equal(401, (await client.GetAsync("/api/users")).Status);   // session revoked
        Assert.Equal("no_active_tenant", (await NewClient().LoginAsync(member.Email!)).Code);

        var list = await owner.GetAsync("/api/users?pageSize=100");
        var row = list.Body.GetProperty("items").EnumerateArray().Single(u => u.GetProperty("id").GetGuid() == member.Id);
        Assert.Equal("Deactivated", row.GetProperty("status").GetString());

        Assert.Equal(204, (await owner.PostAsync($"/api/users/{member.Id}/reactivate")).Status);
        Assert.Equal(200, (await NewClient().LoginAsync(member.Email!)).Status);
    }

    [Fact(DisplayName = "MaxUsers limit enforced on invite (active + invited count)")]
    public async Task MaxUsers()
    {
        var (t, owner, roles) = await OwnerOfAAsync();
        await using (var db = TestDatabase.CreateContext(null))
            await db.Tenants.Where(x => x.Id == t.A.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxUsers, 3));   // owner + both = 2

        var first = await owner.PostAsync("/api/users/invite", new { email = $"n1.{Guid.NewGuid():N}@test.local", roleIds = new[] { roles["Viewer"].Id } });
        Assert.Equal(201, first.Status);
        var second = await owner.PostAsync("/api/users/invite", new { email = $"n2.{Guid.NewGuid():N}@test.local" });
        Assert.Equal(409, second.Status);
        Assert.Equal("max_users_reached", second.Code);
    }

    [Fact(DisplayName = "Invite with roles → user listed as Invited with roles; accept → Active; audit entries written")]
    public async Task InviteFlowAndAudit()
    {
        var (t, owner, roles) = await OwnerOfAAsync();
        var email = $"new.{Guid.NewGuid():N}@test.local";
        var invited = await owner.PostAsync("/api/users/invite", new { email, fullName = "New Hire", roleIds = new[] { roles["Viewer"].Id } });
        var userId = invited.Body.GetProperty("userId").GetGuid();

        var list = await owner.GetAsync($"/api/users?search={Uri.EscapeDataString(email)}");
        var row = list.Body.GetProperty("items")[0];
        Assert.Equal("Invited", row.GetProperty("status").GetString());
        Assert.Equal("Viewer", row.GetProperty("roles")[0].GetProperty("name").GetString());

        var mail = await factory.Emails.WaitForAsync(email, "invited");
        var token = System.Text.RegularExpressions.Regex.Match(mail.Text, "token=([A-Za-z0-9_-]+)").Groups[1].Value;
        var client = NewClient();
        Assert.Equal(200, (await client.PostAsync("/api/auth/invite/accept", new { token, fullName = "New Hire", password = "Brand-New-Pass#77" })).Status);
        Assert.Contains("Users.View", (await client.GetAsync("/api/auth/me")).Body.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));

        var audit = await owner.GetAsync("/api/audit?action=user.");
        var actions = audit.Body.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("action").GetString()).ToList();
        Assert.Contains("user.invited", actions);
        Assert.Contains(audit.Body.GetProperty("items").EnumerateArray(), a => a.GetProperty("entityId").GetGuid() == userId);
    }
}
