using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Properties;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Access;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EAS.PropertyERP.Infrastructure.Seeding;

/// <summary>Bound from "DevSeed" (user-secrets). Emails are not secret; Password is.</summary>
public sealed class DevSeedOptions
{
    public const string SectionName = "DevSeed";
    public string Password { get; set; } = string.Empty;
    public string PlatformAdminEmail { get; set; } = "platform.admin@eas-dev.local";
    public string OwnerAEmail { get; set; } = "owner.a@eas-dev.local";
    public string OwnerBEmail { get; set; } = "owner.b@eas-dev.local";
    public string BothEmail { get; set; } = "both@eas-dev.local";
    public string NoTenantEmail { get; set; } = "no.tenant@eas-dev.local";
    public string InviteeEmail { get; set; } = "invitee@eas-dev.local";
    // Demo accounts (easy to type in a presentation).
    public string DemoAdminEmail { get; set; } = "admin@gmail.com";
    public string DemoOwnerEmail { get; set; } = "bilal@gmail.com";
    public string DemoManagerEmail { get; set; } = "ali@gmail.com";
    public string DemoViewerEmail { get; set; } = "sara@gmail.com";
}

/// <summary>
/// DEVELOPMENT ONLY (registered only when Environment = Development). Idempotent.
/// Seeds: 1 platform admin, Tenant A + B with one owner each, a user in both tenants (login "many" path),
/// a user with no membership (login "0" path) and a pending invite (accept-invite screen → dev-mailbox).
/// </summary>
public sealed class DevDataSeeder(IServiceScopeFactory scopes, IConfiguration config, ILogger<DevDataSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var o = config.GetSection(DevSeedOptions.SectionName).Get<DevSeedOptions>() ?? new DevSeedOptions();
        if (string.IsNullOrWhiteSpace(o.Password))
        {
            logger.LogWarning("Dev seed skipped: DevSeed:Password is not set in user-secrets.");
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
        {
            logger.LogWarning("Dev seed skipped: database has pending migrations (run 'dotnet ef database update').");
            return;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var admin = await EnsureUserAsync(users, o.PlatformAdminEmail, "EAS Platform Admin", o.Password, platformAdmin: true);
        var ownerA = await EnsureUserAsync(users, o.OwnerAEmail, "Owner A", o.Password);
        var ownerB = await EnsureUserAsync(users, o.OwnerBEmail, "Owner B", o.Password);
        var both = await EnsureUserAsync(users, o.BothEmail, "Both Tenants User", o.Password);
        await EnsureUserAsync(users, o.NoTenantEmail, "No Tenant User", o.Password);

        var tenantA = await EnsureTenantAsync(db, "alpha-plaza", "Alpha Plaza Group", admin.Id, ct);
        var tenantB = await EnsureTenantAsync(db, "beta-holdings", "Beta Holdings", admin.Id, ct);
        await EnsureMembershipAsync(db, tenantA.Id, ownerA.Id, owner: true, ct);
        await EnsureMembershipAsync(db, tenantB.Id, ownerB.Id, owner: true, ct);
        await EnsureMembershipAsync(db, tenantA.Id, both.Id, owner: false, ct);
        await EnsureMembershipAsync(db, tenantB.Id, both.Id, owner: false, ct);
        await db.SaveChangesAsync(ct);

        // System roles per tenant; owners hold "Owner"; the multi-tenant user is Admin in A and Viewer in B.
        await EnsureRolesAsync(tenantA.Id, ownerA.Id, both.Id, SystemRoles.Admin, ct);
        await EnsureRolesAsync(tenantB.Id, ownerB.Id, both.Id, SystemRoles.Viewer, ct);

        // Demo tenant: owner + manager (Admin role) + viewer, with sample plazas and shops.
        await EnsureUserAsync(users, o.DemoAdminEmail, "Super Admin", o.Password, platformAdmin: true);
        var demoOwner = await EnsureUserAsync(users, o.DemoOwnerEmail, "Bilal Yousaf", o.Password);
        var demoManager = await EnsureUserAsync(users, o.DemoManagerEmail, "Ali Raza", o.Password);
        var demoViewer = await EnsureUserAsync(users, o.DemoViewerEmail, "Sara Khan", o.Password);
        var demo = await EnsureTenantAsync(db, "bilal-properties", "Bilal Properties", admin.Id, ct);
        await EnsureMembershipAsync(db, demo.Id, demoOwner.Id, owner: true, ct);
        await EnsureMembershipAsync(db, demo.Id, demoManager.Id, owner: false, ct);
        await EnsureMembershipAsync(db, demo.Id, demoViewer.Id, owner: false, ct);
        await db.SaveChangesAsync(ct);
        await EnsureRolesAsync(demo.Id, demoOwner.Id, demoManager.Id, SystemRoles.Admin, ct);
        await EnsureRolesAsync(demo.Id, demoOwner.Id, demoViewer.Id, SystemRoles.Viewer, ct);
        await EnsureDemoPropertiesAsync(demo.Id, demoOwner.Id, ct);

        var invitee = await users.FindByEmailAsync(o.InviteeEmail);
        var hasPendingInvite = invitee is not null && await db.UserInvites.AnyAsync(
            i => i.UserId == invitee.Id && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > DateTimeOffset.UtcNow, ct);
        if (invitee?.PasswordHash is null && !hasPendingInvite)
        {
            var invites = scope.ServiceProvider.GetRequiredService<InviteService>();
            await invites.CreateAsync(tenantA.Id, o.InviteeEmail, null, ownerA.Id, ct: ct);
            logger.LogInformation("Dev seed: invite created for {Email}; link written to dev-mailbox.", o.InviteeEmail);
        }

        logger.LogInformation("Dev seed complete (platform admin, 2 tenants, owners, multi-tenant user, no-tenant user).");
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    private async Task EnsureRolesAsync(Guid tenantId, Guid ownerId, Guid memberId, string memberRole, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, Guid.Empty);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roles = await SystemRoleSeeder.EnsureAsync(db, DateTimeOffset.UtcNow, ct);

        foreach (var (userId, role) in new[] { (ownerId, roles[SystemRoles.Owner]), (memberId, roles[memberRole]) })
        {
            if (!await db.UserRoles.AnyAsync(ur => ur.UserId == userId && ur.RoleId == role.Id, ct))
                db.UserRoles.Add(new UserRole { UserId = userId, RoleId = role.Id });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Sample plazas and shops for the demo tenant (only when it has none).</summary>
    private async Task EnsureDemoPropertiesAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, userId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.Plazas.AnyAsync(ct)) return;

        var now = DateTimeOffset.UtcNow;
        string[] occupants = ["Khan Electronics", "Madina Cloth House", "Al-Noor Pharmacy", "City Mobile Zone", "Bismillah Jewellers", "Punjab Shoes"];
        var plazas = new[]
        {
            new Plaza { Id = Uuid.New(), Name = "Bilal Trade Center", Code = "BTC", Address = "Main Boulevard, Gulberg III", City = "Lahore", Floors = 4, CreatedAt = now, CreatedByUserId = userId },
            new Plaza { Id = Uuid.New(), Name = "City Heights Plaza", Code = "CHP", Address = "Satellite Town, Block B", City = "Rawalpindi", Floors = 3, CreatedAt = now, CreatedByUserId = userId },
        };
        db.Plazas.AddRange(plazas);
        foreach (var (plaza, p) in plazas.Select((plaza, p) => (plaza, p)))
        {
            for (var i = 1; i <= 8; i++)
            {
                var status = i % 4 == 0 ? UnitStatus.Available : i % 7 == 0 ? UnitStatus.Sold : i % 5 == 0 ? UnitStatus.Reserved : UnitStatus.Rented;
                db.Units.Add(new Unit
                {
                    Id = Uuid.New(), PlazaId = plaza.Id, UnitNo = $"{(i <= 4 ? "G" : "F")}-{i:00}", Floor = i <= 4 ? "Ground" : "First",
                    Type = i == 8 ? UnitType.Office : UnitType.Shop, Status = status, AreaSqFt = 180 + i * 35,
                    MonthlyRent = 45000 + i * 7500 + p * 5000, SalePrice = status == UnitStatus.Sold ? 12500000 : null,
                    OccupantName = status is UnitStatus.Rented or UnitStatus.Sold ? occupants[(i + p) % occupants.Length] : null, CreatedAt = now,
                });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Creates the user if missing and makes sure it signs in with DevSeed:Password. The hash is set directly so a
    /// simple demo password works — DEVELOPMENT ONLY; real users always go through the password policy.
    /// </summary>
    private async Task<AppUser> EnsureUserAsync(UserManager<AppUser> users, string email, string name, string password, bool platformAdmin = false)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is not null)
        {
            if (user.PasswordHash is not null && users.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
            {
                user.PasswordHash = users.PasswordHasher.HashPassword(user, password);
                await users.UpdateAsync(user);
            }
            return user;
        }

        user = new AppUser
        {
            Id = Uuid.New(), UserName = email, Email = email, EmailConfirmed = true, FullName = name,
            IsPlatformAdmin = platformAdmin, CreatedAt = DateTimeOffset.UtcNow,
        };
        user.PasswordHash = users.PasswordHasher.HashPassword(user, password);
        var result = await users.CreateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException("Dev seed user creation failed: " +
                                                string.Join(" ", result.Errors.Select(e => e.Description)));
        return user;
    }

    private static async Task<Tenant> EnsureTenantAsync(AppDbContext db, string code, string name, Guid createdBy, CancellationToken ct)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Code == code && t.DeletedAt == null, ct);
        if (tenant is not null) return tenant;
        var organization = await db.Organizations.FirstOrDefaultAsync(o => o.Name == name && o.DeletedAt == null, ct);
        if (organization is null)
        {
            organization = new Organization { Id = Uuid.New(), Name = name, CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = createdBy };
            db.Organizations.Add(organization);
        }
        tenant = new Tenant
        {
            Id = Uuid.New(), OrganizationId = organization.Id, Code = code, Name = name, Status = TenantStatus.Active,
            CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = createdBy,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(ct);
        return tenant;
    }

    private static async Task EnsureMembershipAsync(AppDbContext db, Guid tenantId, Guid userId, bool owner, CancellationToken ct)
    {
        if (await db.TenantMemberships.AnyAsync(m => m.TenantId == tenantId && m.UserId == userId, ct)) return;
        db.TenantMemberships.Add(new TenantMembership
        {
            Id = Uuid.New(), TenantId = tenantId, UserId = userId, IsOwner = owner, IsActive = true, JoinedAt = DateTimeOffset.UtcNow,
        });
    }
}
