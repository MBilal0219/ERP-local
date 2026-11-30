using System.Text.Json;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Access;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Access;
using EAS.PropertyERP.Infrastructure.Company;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Modules;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Modules.Platform;

/// <summary>
/// M01 §5 — creates a tenant in ONE database transaction: tenant + system roles + head office + modules
/// (ACCOUNTS unless others are chosen) + owner (new or existing user) + owner membership/role + invite + platform audit. The invite email is queued only after commit, so a
/// failed provisioning never emails a dead link; an email failure never undoes the tenant (resend-invite).
/// </summary>
public sealed partial class ProvisioningService(IServiceScopeFactory scopes, IHttpContextAccessor http, IClock clock)
{
    private static readonly string[] DefaultModules = [ErpModules.Accounts];

    public async Task<Guid> CreateTenantAsync(CreateTenantCommand command, Guid platformUserId, CancellationToken ct = default)
    {
        var code = command.Code.Trim().ToLowerInvariant();
        if (!CodePattern().IsMatch(code))
            throw ProblemException.BadRequest(PlatformErrors.TenantCodeInvalid, "Code must be 3–64 lowercase letters, digits or single hyphens.");

        var modules = command.Modules ?? DefaultModules;
        if (modules.SelectMany(m => ErpModules.Find(m) is null ? [m] : ErpModules.WithDependencies(m)).FirstOrDefault(m => ErpModules.Find(m) is not { IsAvailable: true }) is { } bad)
            throw ProblemException.BadRequest(PlatformErrors.ModuleNotAvailable, $"The module {bad} cannot be switched on.");

        var tenantId = Uuid.New();
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, platformUserId);   // provisioning context
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var invites = scope.ServiceProvider.GetRequiredService<InviteService>();

        if (!await db.Organizations.AnyAsync(o => o.Id == command.OrganizationId && o.DeletedAt == null, ct))
            throw ProblemException.BadRequest(PlatformErrors.OrganizationNotFound, "Choose an existing organization.");
        if (await db.Tenants.AnyAsync(t => t.Code == code && t.DeletedAt == null, ct))
            throw new ProblemException(409, PlatformErrors.TenantCodeTaken, "This code is already used by another tenant.");

        var now = clock.UtcNow;
        CreatedInvite? invite = null;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.Tenants.Add(new Tenant
            {
                Id = tenantId, OrganizationId = command.OrganizationId, Name = command.Name.Trim(), Code = code, Status = TenantStatus.Active,
                MaxPlazas = command.Limits.MaxPlazas, MaxUnits = command.Limits.MaxUnits, MaxUsers = command.Limits.MaxUsers,
                SupportExpiresOn = command.Limits.SupportExpiresOn, PlanCode = command.Limits.PlanCode?.Trim(),
                CreatedAt = now, CreatedByUserId = platformUserId,
            });
            await db.SaveChangesAsync(ct);

            var roles = await SystemRoleSeeder.EnsureAsync(db, now, ct);
            Guid ownerId;
            if (command.OwnerPassword is { } password)
            {
                var email = command.OwnerEmail.Trim();
                ownerId = await invites.CreateWithPasswordAsync(tenantId, email, string.IsNullOrWhiteSpace(command.OwnerFullName) ? email : command.OwnerFullName, password, asOwner: true, ct: ct);
                db.PlatformAuditLogs.Add(new PlatformAuditLog
                {
                    Id = Uuid.New(), TenantId = tenantId, UserId = platformUserId, Action = AuditActions.PasswordSetByAdmin, EntityType = "User",
                    EntityId = ownerId, At = now, Ip = http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
                });
            }
            else
            {
                invite = await invites.CreateAsync(tenantId, command.OwnerEmail.Trim(), command.OwnerFullName, platformUserId, asOwner: true, sendEmail: false, ct: ct);
                ownerId = invite.UserId;
            }
            db.UserRoles.Add(new UserRole { UserId = ownerId, RoleId = roles[SystemRoles.Owner].Id });
            var headOffice = await BranchSeeder.EnsureHeadOfficeAsync(db, platformUserId, now, ct);
            await BranchSeeder.EnsureAssignedAsync(db, ownerId, headOffice, ct);
            await scope.ServiceProvider.GetRequiredService<ModuleActivator>().EnableAsync(tenantId, modules, platformUserId, ct);
            db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                Id = Uuid.New(), TenantId = tenantId, UserId = platformUserId, Action = AuditActions.TenantCreated,
                EntityType = "Tenant", EntityId = tenantId, At = now,
                ChangesJson = JsonSerializer.Serialize(new { command.OrganizationId, command.Name, code, ownerEmail = command.OwnerEmail, command.Limits, modules }),
                Ip = http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        if (invite is not null) invites.SendInviteEmail(invite);
        return tenantId;
    }

    /// <summary>Slug: 3–64 chars, lowercase letters/digits, single hyphens between parts.</summary>
    [GeneratedRegex("^(?=.{3,64}$)[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex CodePattern();
}
