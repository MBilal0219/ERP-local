using System.Collections.Concurrent;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Jobs;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EAS.PropertyERP.IsolationTests.Harness;

/// <summary>
/// TEST-ONLY Hangfire job (T14): runs through the real TenantJob base, records which tenants' rows it could see
/// (including a raw SQL read that bypasses the EF filter) and writes one row.
/// </summary>
public sealed class ProbeTenantJob(IServiceScopeFactory scopes, ILogger<ProbeTenantJob> logger) : TenantJob(scopes, logger)
{
    public sealed record Observation(IReadOnlyList<Guid> EfVisible, IReadOnlyList<Guid> RawSqlVisible, Guid WrittenRowId);

    public static ConcurrentDictionary<Guid, Observation> Seen { get; } = new();

    public Task RunAsync(Guid tenantId, Guid marker) => RunInTenantAsync(tenantId, async sp =>
    {
        var db = sp.GetRequiredService<AppDbContext>();
        var ef = await db.AuditLogs.Select(a => a.TenantId).Distinct().ToListAsync();
        var raw = await db.Database.SqlQueryRaw<Guid>("SELECT DISTINCT TenantId AS Value FROM dbo.AuditLog").ToListAsync();
        var row = new AuditLog { Id = Uuid.New(), Action = "job.probe", At = DateTimeOffset.UtcNow };
        db.AuditLogs.Add(row);
        await db.SaveChangesAsync();
        Seen[marker] = new Observation(ef, raw, row.Id);
    });
}
