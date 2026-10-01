using System.Text.Json;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace EAS.PropertyERP.Infrastructure.Auditing;

/// <summary>
/// Writes each entry in its own DI scope: tenant entries run with that tenant's context
/// (so SaveChanges stamping + RLS block predicates apply); others go to PlatformAuditLog.
/// </summary>
public sealed class AuditLogger(IServiceScopeFactory scopes, IHttpContextAccessor http, IClock clock) : IAuditLogger
{
    public async Task WriteAsync(AuditEntry entry, CancellationToken ct = default)
    {
        var context = http.HttpContext;
        var ip = context?.Connection.RemoteIpAddress?.ToString();
        var ua = context?.Request.Headers.UserAgent.ToString();
        var userAgent = string.IsNullOrEmpty(ua) ? null : ua[..Math.Min(ua.Length, 512)];
        var changes = entry.Changes is null ? null : JsonSerializer.Serialize(entry.Changes);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (entry.TenantId is { } tenantId)
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, entry.UserId ?? Guid.Empty);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Uuid.New(), UserId = entry.UserId, Action = entry.Action, EntityType = entry.EntityType,
                EntityId = entry.EntityId, ChangesJson = changes, Ip = ip, UserAgent = userAgent, At = clock.UtcNow,
            });
        }
        else
        {
            db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                Id = Uuid.New(), TenantId = entry.SubjectTenantId, UserId = entry.UserId, Action = entry.Action, EntityType = entry.EntityType,
                EntityId = entry.EntityId, ChangesJson = changes, Ip = ip, UserAgent = userAgent, At = clock.UtcNow,
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
