using EAS.PropertyERP.IsolationTests.Harness;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.IsolationTests.Platform;

/// <summary>Organizations (platform master data) and the delete flows: organization, tenant (soft delete) and tenant user.</summary>
[Collection(ApiCollection.Name)]
public sealed class OrganizationAndDeleteTests(ApiFactory factory)
{
    private readonly TestData _data = new(factory);
    private AuthClient NewClient() => new(factory.CreateApiClient());

    private async Task<AuthClient> PlatformAsync()
    {
        var admin = await _data.UserAsync("platform", platformAdmin: true);
        var client = NewClient();
        await client.LoginAsync(admin.Email!);
        return client;
    }

    [Fact(DisplayName = "Organizations: create/update/list/detail; unique name; tenant needs an organization; delete blocked while it has tenants")]
    public async Task OrganizationLifecycle()
    {
        var platform = await PlatformAsync();
        var name = $"Org {Guid.NewGuid():N}";

        var created = await platform.PostAsync("/api/platform/organizations", new { name, contactName = "Ali", email = "ali@test.local", city = "Lahore" });
        Assert.Equal(201, created.Status);
        var orgId = created.Body.GetProperty("id").GetGuid();
        Assert.Equal("organization_name_taken", (await platform.PostAsync("/api/platform/organizations", new { name })).Code);
        Assert.Equal("validation_failed", (await platform.PostAsync("/api/platform/organizations", new { name = "" })).Code);

        var updated = await platform.PutAsync($"/api/platform/organizations/{orgId}", new { name, contactName = "Ali Khan", phone = "0300-0000000" });
        Assert.Equal("Ali Khan", updated.Body.GetProperty("contactName").GetString());
        var list = await platform.GetAsync($"/api/platform/organizations?search={Uri.EscapeDataString(name)}");
        Assert.Equal(0, list.Body.GetProperty("items")[0].GetProperty("tenants").GetInt32());

        var code = $"org-{Guid.NewGuid():N}"[..20];
        var tenant = new { name = "Org Workspace", code, ownerEmail = $"o.{Guid.NewGuid():N}@test.local" };
        Assert.Equal("validation_failed", (await platform.PostAsync("/api/platform/tenants", tenant)).Code);
        Assert.Equal("organization_not_found",
            (await platform.PostAsync("/api/platform/tenants", new { organizationId = Guid.NewGuid(), tenant.name, tenant.code, tenant.ownerEmail })).Code);
        var createdTenant = await platform.PostAsync("/api/platform/tenants", new { organizationId = orgId, tenant.name, tenant.code, tenant.ownerEmail });
        Assert.Equal(201, createdTenant.Status);
        Assert.Equal(name, createdTenant.Body.GetProperty("organizationName").GetString());
        var tenantId = createdTenant.Body.GetProperty("id").GetGuid();

        var detail = await platform.GetAsync($"/api/platform/organizations/{orgId}");
        Assert.Equal(tenantId, detail.Body.GetProperty("tenants")[0].GetProperty("id").GetGuid());
        Assert.Equal(1, (await platform.GetAsync($"/api/platform/tenants?organizationId={orgId}")).Body.GetProperty("total").GetInt32());

        var blocked = await platform.DeleteAsync($"/api/platform/organizations/{orgId}");
        Assert.Equal(409, blocked.Status);
        Assert.Equal("organization_in_use", blocked.Code);

        Assert.Equal(204, (await platform.DeleteAsync($"/api/platform/tenants/{tenantId}")).Status);
        Assert.Equal(204, (await platform.DeleteAsync($"/api/platform/organizations/{orgId}")).Status);
        Assert.Equal("organization_not_found", (await platform.GetAsync($"/api/platform/organizations/{orgId}")).Code);
        Assert.Equal(201, (await platform.PostAsync("/api/platform/organizations", new { name })).Status);   // name is free again

        await using var db = TestDatabase.CreateContext(null, platform: true);
        var actions = await db.PlatformAuditLogs.Where(a => a.EntityId == orgId).Select(a => a.Action).ToListAsync();
        Assert.Equal(["organization.created", "organization.deleted", "organization.updated"], actions.Order().ToList());
    }

    [Fact(DisplayName = "Organizations are platform-only: tenant tokens are rejected")]
    public async Task OrganizationsArePlatformOnly()
    {
        var t = await _data.TwoTenantsAsync();
        var owner = NewClient();
        await owner.LoginAsync(t.OwnerA.Email!);
        Assert.Equal(403, (await owner.GetAsync("/api/platform/organizations")).Status);
        Assert.Equal(403, (await owner.PostAsync("/api/platform/organizations", new { name = "Sneaky" })).Status);
    }

    [Fact(DisplayName = "Tenant delete (soft): members locked out, gone from lists, code reusable, other tenants untouched")]
    public async Task TenantDelete()
    {
        var t = await _data.TwoTenantsAsync();
        var platform = await PlatformAsync();
        var ownerA = NewClient();
        await ownerA.LoginAsync(t.OwnerA.Email!);
        var ownerB = NewClient();
        await ownerB.LoginAsync(t.OwnerB.Email!);

        Assert.Equal(204, (await platform.DeleteAsync($"/api/platform/tenants/{t.A.Id}")).Status);
        Assert.Equal(403, (await ownerA.GetAsync("/api/users")).Status);                    // locked out on the next request
        Assert.Equal("no_active_tenant", (await NewClient().LoginAsync(t.OwnerA.Email!)).Code);
        Assert.Equal(200, (await ownerB.GetAsync("/api/users")).Status);                    // tenant B untouched

        Assert.Equal("tenant_not_found", (await platform.GetAsync($"/api/platform/tenants/{t.A.Id}")).Code);
        Assert.Equal("tenant_not_found", (await platform.DeleteAsync($"/api/platform/tenants/{t.A.Id}")).Code);
        Assert.Equal(0, (await platform.GetAsync($"/api/platform/tenants?search={Uri.EscapeDataString(t.A.Code)}")).Body.GetProperty("total").GetInt32());

        var reuse = await platform.PostAsync("/api/platform/tenants",
            new { organizationId = t.A.OrganizationId, name = "Reborn", code = t.A.Code, ownerEmail = $"r.{Guid.NewGuid():N}@test.local" });
        Assert.Equal(201, reuse.Status);

        await using var db = TestDatabase.CreateContext(null, platform: true);
        Assert.True(await db.PlatformAuditLogs.AnyAsync(a => a.Action == "tenant.deleted" && a.TenantId == t.A.Id));
        Assert.True(await db.Tenants.AnyAsync(x => x.Id == t.A.Id && x.DeletedAt != null));   // row kept
    }

    [Fact(DisplayName = "Remove user: membership + roles gone, next request rejected, owner/self protected, other tenant → 404, can be re-invited")]
    public async Task RemoveUser()
    {
        var t = await _data.TwoTenantsAsync();
        var owner = NewClient();
        await owner.LoginAsync(t.OwnerA.Email!);
        var member = await _data.MemberWithRoleAsync(t.A.Id, "Viewer");
        var client = NewClient();
        await client.LoginAsync(member.Email!);
        Assert.Equal(200, (await client.GetAsync("/api/users")).Status);
        Assert.Equal(member.Email, (await owner.GetAsync($"/api/users/{member.Id}")).Body.GetProperty("email").GetString());

        Assert.Equal("cannot_remove_owner", (await owner.DeleteAsync($"/api/users/{t.OwnerA.Id}")).Code);
        Assert.Equal("user_not_found", (await owner.DeleteAsync($"/api/users/{t.OwnerB.Id}")).Code);   // other tenant's user
        Assert.Equal(403, (await client.DeleteAsync($"/api/users/{t.Both.Id}")).Status);               // Viewer lacks Users.Manage

        Assert.Equal(204, (await owner.DeleteAsync($"/api/users/{member.Id}")).Status);
        Assert.NotEqual(200, (await client.GetAsync("/api/users")).Status);
        Assert.Equal("no_active_tenant", (await NewClient().LoginAsync(member.Email!)).Code);
        Assert.Equal("user_not_found", (await owner.GetAsync($"/api/users/{member.Id}")).Code);
        var list = await owner.GetAsync("/api/users?pageSize=100");
        Assert.DoesNotContain(list.Body.GetProperty("items").EnumerateArray(), u => u.GetProperty("id").GetGuid() == member.Id);

        await using (var db = TestDatabase.CreateContext(t.A.Id))
        {
            Assert.False(await db.UserRoles.AnyAsync(ur => ur.UserId == member.Id));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "user.removed" && a.EntityId == member.Id));
        }

        Assert.Equal(201, (await owner.PostAsync("/api/users/invite", new { email = member.Email })).Status);   // can come back
        Assert.Equal(204, (await owner.DeleteAsync($"/api/users/{t.Both.Id}")).Status);
        var both = NewClient();
        Assert.Equal(200, (await both.LoginAsync(t.Both.Email!)).Status);   // still a member of tenant B
    }
}
