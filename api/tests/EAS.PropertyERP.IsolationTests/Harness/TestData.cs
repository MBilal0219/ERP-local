using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.IsolationTests.Harness;

/// <summary>Creates isolated data per test (unique emails/codes) through the real services.</summary>
public sealed class TestData(ApiFactory factory)
{
    public const string Password = "Iso-Test-Pass#2026";

    public async Task<AppUser> UserAsync(string label, bool platformAdmin = false, string password = Password)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = $"{label}.{Guid.NewGuid():N}@test.local";
        var user = new AppUser
        {
            Id = Uuid.New(), UserName = email, Email = email, EmailConfirmed = true, FullName = label,
            IsPlatformAdmin = platformAdmin, CreatedAt = DateTimeOffset.UtcNow,
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    }

    public async Task<Tenant> TenantAsync(string name, Guid createdBy, TenantStatus status = TenantStatus.Active)
    {
        await using var db = TestDatabase.CreateContext(null);
        var organization = await OrganizationAsync(name, createdBy);
        var tenant = new Tenant
        {
            Id = Uuid.New(), OrganizationId = organization.Id, Name = $"{name} {Guid.NewGuid():N}"[..Math.Min(name.Length + 9, 60)], Code = $"t-{Guid.NewGuid():N}",
            Status = status, CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = createdBy,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        await using (var own = TestDatabase.CreateContext(tenant.Id))
            await EAS.PropertyERP.Infrastructure.Company.BranchSeeder.EnsureHeadOfficeAsync(own, createdBy, DateTimeOffset.UtcNow, CancellationToken.None);
        return tenant;
    }

    public async Task<Organization> OrganizationAsync(string name, Guid createdBy)
    {
        await using var db = TestDatabase.CreateContext(null);
        var organization = new Organization { Id = Uuid.New(), Name = $"{name} {Guid.NewGuid():N}", CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = createdBy };
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        return organization;
    }

    public async Task MemberAsync(Guid tenantId, Guid userId, bool owner = false, bool active = true)
    {
        await using var db = TestDatabase.CreateContext(null);
        db.TenantMemberships.Add(new TenantMembership
        {
            Id = Uuid.New(), TenantId = tenantId, UserId = userId, IsOwner = owner, IsActive = active, JoinedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        await using var own = TestDatabase.CreateContext(tenantId);
        var headOffice = await EAS.PropertyERP.Infrastructure.Company.BranchSeeder.EnsureHeadOfficeAsync(own, userId, DateTimeOffset.UtcNow, CancellationToken.None);
        await EAS.PropertyERP.Infrastructure.Company.BranchSeeder.EnsureAssignedAsync(own, userId, headOffice, CancellationToken.None);
    }

    /// <summary>Two tenants, an owner each and one user in both (the M01 §9 setup).</summary>
    public async Task<TwoTenants> TwoTenantsAsync()
    {
        var ownerA = await UserAsync("owner-a");
        var ownerB = await UserAsync("owner-b");
        var both = await UserAsync("both");
        var a = await TenantAsync("Tenant A", ownerA.Id);
        var b = await TenantAsync("Tenant B", ownerB.Id);
        await MemberAsync(a.Id, ownerA.Id, owner: true);
        await MemberAsync(b.Id, ownerB.Id, owner: true);
        await MemberAsync(a.Id, both.Id);
        await MemberAsync(b.Id, both.Id);
        return new TwoTenants(a, b, ownerA, ownerB, both);
    }

    public async Task SetTenantStatusAsync(Guid tenantId, TenantStatus status)
    {
        await using var db = TestDatabase.CreateContext(null);
        await db.Tenants.Where(t => t.Id == tenantId).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, status));
        factory.Services.GetRequiredService<AuthStateCache>().InvalidateTenant(tenantId);
    }

    public async Task SetMembershipActiveAsync(Guid tenantId, Guid userId, bool active)
    {
        await using var db = TestDatabase.CreateContext(null);
        await db.TenantMemberships.Where(m => m.TenantId == tenantId && m.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, active));
        factory.Services.GetRequiredService<AuthStateCache>().InvalidateMembership(tenantId, userId);
    }

    /// <summary>Switches a module (and its dependencies) on through the real service, as the super admin does.</summary>
    public async Task EnableModuleAsync(Guid tenantId, string code, bool enabled = true)
    {
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<EAS.PropertyERP.Core.Tenancy.ITenantContextSetter>().SetPlatform(Guid.Empty);
        await scope.ServiceProvider.GetRequiredService<EAS.PropertyERP.Modules.Company.ModuleSwitches.ModuleSwitchService>().SetAsync(tenantId, code, enabled);
    }

    public async Task<Guid> BranchAsync(Guid tenantId, string code)
    {
        await using var db = TestDatabase.CreateContext(tenantId);
        var branch = new EAS.PropertyERP.Core.Company.Branch { Id = Uuid.New(), Code = code, Name = $"Branch {code}", CreatedAt = DateTimeOffset.UtcNow };
        db.Branches.Add(branch);
        await db.SaveChangesAsync();
        return branch.Id;
    }

    /// <summary>Owner / Admin / Viewer of the tenant (created if missing, as provisioning does).</summary>
    public async Task<IReadOnlyDictionary<string, EAS.PropertyERP.Core.Access.Role>> SystemRolesAsync(Guid tenantId)
    {
        _ = factory.Services;   // host started → permission catalog synced
        await using var db = TestDatabase.CreateContext(tenantId);
        return await EAS.PropertyERP.Infrastructure.Access.SystemRoleSeeder.EnsureAsync(db, DateTimeOffset.UtcNow, CancellationToken.None);
    }

    public async Task AssignRoleAsync(Guid tenantId, Guid userId, Guid roleId)
    {
        await using var db = TestDatabase.CreateContext(tenantId);
        db.UserRoles.Add(new EAS.PropertyERP.Core.Access.UserRole { UserId = userId, RoleId = roleId });
        await db.SaveChangesAsync();
    }

    /// <summary>A user who is an active member of the tenant holding the given system role.</summary>
    public async Task<AppUser> MemberWithRoleAsync(Guid tenantId, string systemRole, string label = "member")
    {
        var user = await UserAsync(label);
        await MemberAsync(tenantId, user.Id);
        var roles = await SystemRolesAsync(tenantId);
        await AssignRoleAsync(tenantId, user.Id, roles[systemRole].Id);
        return user;
    }

    public async Task<Guid> AuditRowAsync(Guid tenantId, string action = "test.row")
    {
        await using var db = TestDatabase.CreateContext(tenantId);
        var row = new EAS.PropertyERP.Core.Auditing.AuditLog { Id = Uuid.New(), Action = action, At = DateTimeOffset.UtcNow };
        db.AuditLogs.Add(row);
        await db.SaveChangesAsync();
        return row.Id;
    }
}

public sealed record TwoTenants(Tenant A, Tenant B, AppUser OwnerA, AppUser OwnerB, AppUser Both);
