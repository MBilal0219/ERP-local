using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Company.ModuleSwitches;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EAS.PropertyERP.Modules.Platform.UniversalTenant;

/// <summary>
/// "UniversalTenant" configuration: EAS's own testing company. Email and password come only from configuration
/// (user-secrets in Development; environment variables UniversalTenant__Email / UniversalTenant__Password on the server).
/// </summary>
public sealed class UniversalTenantOptions
{
    public const string SectionName = "UniversalTenant";
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Name { get; set; } = "EAS Universal";
    public string Code { get; set; } = "eas-universal";
    public string OrganizationName { get; set; } = "EAS (internal)";
}

/// <summary>
/// Creates the universal tenant: an organization of its own, the tenant with every available module, its owner
/// (signs in straight away: no forced password change, no email) and ReceivesNewModules on, so every module made
/// available later is switched on for it at the next start (<see cref="NewModulesSync"/>). Idempotent: when the
/// tenant exists only ReceivesNewModules is ensured; an existing login is never changed.
/// </summary>
public static class UniversalTenantSeeder
{
    public const string CommandName = "seed-universal-tenant";

    public static async Task<string> EnsureAsync(IServiceProvider services, UniversalTenantOptions o, CancellationToken ct = default)
    {
        var email = o.Email.Trim();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var switches = scope.ServiceProvider.GetRequiredService<ModuleSwitchService>();

        var existing = await db.Tenants.FirstOrDefaultAsync(t => t.Code == o.Code && t.DeletedAt == null, ct);
        if (existing is not null)
        {
            await switches.SetReceivesNewModulesAsync(existing.Id, true, ct);
            await switches.EnableAvailableAsync(existing.Id, onlyUndecided: true, ct);
            return $"Universal tenant {o.Code} already exists; it receives new modules.";
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(email) is not null)
            throw new InvalidOperationException($"{email} already has a login. Choose another UniversalTenant:Email.");

        // Actor = the first platform admin (the tenant shows who created it); the records need one to exist.
        var actor = await db.Users.Where(u => u.IsPlatformAdmin).OrderBy(u => u.CreatedAt).Select(u => u.Id).FirstOrDefaultAsync(ct);
        if (actor == Guid.Empty)
            throw new InvalidOperationException("No platform admin yet. Run 'dotnet run -- seed-platform-admin' first.");
        var organizationId = await db.Organizations.Where(x => x.Name == o.OrganizationName && x.DeletedAt == null)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (organizationId is null)
        {
            var organization = new Organization
            {
                Id = Core.Common.Uuid.New(), Name = o.OrganizationName, CreatedAt = DateTimeOffset.UtcNow, CreatedByUserId = actor,
            };
            db.Organizations.Add(organization);
            await db.SaveChangesAsync(ct);
            organizationId = organization.Id;
        }

        var allModules = ErpModules.ToSwitchOn(new Dictionary<string, bool>(), onlyUndecided: false);
        var tenantId = await scope.ServiceProvider.GetRequiredService<ProvisioningService>().CreateTenantAsync(
            new CreateTenantCommand(organizationId.Value, o.Name, o.Code, email, "EAS Maintenance", new TenantLimits(null, null, null, null, null),
                allModules, o.Password), actor, ct);

        // The owner is EAS itself: no forced change at first sign-in.
        var owner = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("Owner was not created.");
        owner.MustChangePassword = false;
        owner.EmailConfirmed = true;
        await users.UpdateAsync(owner);

        await switches.SetReceivesNewModulesAsync(tenantId, true, ct);
        return $"Universal tenant {o.Code} created with {allModules.Count} module(s); owner {email}.";
    }

    /// <summary>`EAS.PropertyERP.Api.exe seed-universal-tenant` on the server. Never prints the password. Returns an exit code.</summary>
    public static async Task<int> RunCommandAsync(IServiceProvider services, TextWriter output)
    {
        var o = services.GetRequiredService<IConfiguration>().GetSection(UniversalTenantOptions.SectionName).Get<UniversalTenantOptions>()
                ?? new UniversalTenantOptions();
        if (string.IsNullOrWhiteSpace(o.Email) || string.IsNullOrEmpty(o.Password))
        {
            await output.WriteLineAsync("UniversalTenant:Email and UniversalTenant:Password must be set (user-secrets or environment variables).");
            return 2;
        }
        await using (var scope = services.CreateAsyncScope())
        {
            if ((await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetPendingMigrationsAsync()).Any())
            {
                await output.WriteLineAsync("Database has pending migrations. Run 'dotnet ef database update' first.");
                return 3;
            }
        }
        try
        {
            await output.WriteLineAsync(await EnsureAsync(services, o));
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException or Core.Common.ProblemException)
        {
            await output.WriteLineAsync(e.Message);
            return 4;
        }
    }
}

/// <summary>DEVELOPMENT ONLY: creates the universal tenant at start when UniversalTenant:Password is set in user-secrets.</summary>
public sealed class DevUniversalTenantSeed(IServiceProvider services, IConfiguration config, ILogger<DevUniversalTenantSeed> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var o = config.GetSection(UniversalTenantOptions.SectionName).Get<UniversalTenantOptions>() ?? new UniversalTenantOptions();
        if (string.IsNullOrWhiteSpace(o.Email) || string.IsNullOrEmpty(o.Password))
        {
            logger.LogInformation("Universal tenant seed skipped: UniversalTenant:Email / Password are not set in user-secrets.");
            return;
        }
        await using (var scope = services.CreateAsyncScope())
            if ((await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetPendingMigrationsAsync(ct)).Any()) return;
        try
        {
            logger.LogInformation("{Result}", await UniversalTenantSeeder.EnsureAsync(services, o, ct));
        }
        catch (Exception e) when (e is InvalidOperationException or Core.Common.ProblemException)
        {
            logger.LogWarning("Universal tenant seed: {Message}", e.Message);
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
