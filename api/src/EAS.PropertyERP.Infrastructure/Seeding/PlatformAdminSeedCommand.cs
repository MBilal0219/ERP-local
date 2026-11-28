using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Identity;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Infrastructure.Seeding;

/// <summary>
/// `dotnet run -- seed-platform-admin` (dev) / `EAS.PropertyERP.Api.exe seed-platform-admin` (server).
/// Creates the first EAS platform admin — never via the API (M01 §10). Credentials come ONLY from
/// configuration: PlatformAdmin:Email, PlatformAdmin:Password, optional PlatformAdmin:FullName
/// (user-secrets in Development; environment variables PlatformAdmin__Email / PlatformAdmin__Password on the server).
/// Idempotent. Never prints the password. Returns a process exit code.
/// </summary>
public static class PlatformAdminSeedCommand
{
    public const string Name = "seed-platform-admin";

    public static async Task<int> RunAsync(IServiceProvider services, TextWriter output, IConfiguration? configuration = null)
    {
        var config = configuration ?? services.GetRequiredService<IConfiguration>();
        var email = config["PlatformAdmin:Email"]?.Trim();
        var password = config["PlatformAdmin:Password"];
        var fullName = config["PlatformAdmin:FullName"] is { Length: > 0 } n ? n.Trim() : "EAS Platform Admin";
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            await output.WriteLineAsync("PlatformAdmin:Email and PlatformAdmin:Password must be set (user-secrets or environment variables).");
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if ((await db.Database.GetPendingMigrationsAsync()).Any())
        {
            await output.WriteLineAsync("Database has pending migrations. Run 'dotnet ef database update' first.");
            return 3;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (existing.IsPlatformAdmin)
            {
                await output.WriteLineAsync($"Platform admin {email} already exists — nothing to do.");
                return 0;
            }
            // Q7: platform admins never hold tenant memberships; do not promote a tenant user.
            await output.WriteLineAsync($"{email} is an existing tenant user. Use a separate EAS email for the platform admin.");
            return 4;
        }

        var admin = new AppUser
        {
            Id = Uuid.New(), UserName = email, Email = email, EmailConfirmed = true, FullName = fullName,
            IsPlatformAdmin = true, CreatedAt = DateTimeOffset.UtcNow,
        };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
        {
            await output.WriteLineAsync("Could not create the platform admin: " + string.Join(" ", result.Errors.Select(e => e.Description)));
            return 5;
        }

        db.PlatformAuditLogs.Add(new PlatformAuditLog
        {
            Id = Uuid.New(), UserId = admin.Id, Action = AuditActions.PlatformAdminSeeded, EntityType = "User",
            EntityId = admin.Id, At = DateTimeOffset.UtcNow, ChangesJson = "{\"source\":\"cli\"}",
        });
        await db.SaveChangesAsync();
        await output.WriteLineAsync($"Platform admin {email} created.");
        return 0;
    }
}
