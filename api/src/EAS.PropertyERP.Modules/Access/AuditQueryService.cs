using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Access;

/// <summary>Tenant audit log (named filter + RLS keep it to the current tenant). Newest first.</summary>
public sealed class AuditQueryService(AppDbContext db)
{
    public async Task<PagedResult<AuditItem>> ListAsync(AuditQuery filter, CancellationToken ct = default)
    {
        var page = new PageRequest(filter.Page, filter.PageSize);
        var query = db.AuditLogs.AsNoTracking();
        if (filter.UserId is { } userId) query = query.Where(a => a.UserId == userId);
        if (filter.EntityId is { } entityId) query = query.Where(a => a.EntityId == entityId);   // one document's history
        if (!string.IsNullOrWhiteSpace(filter.Action)) query = query.Where(a => a.Action.StartsWith(filter.Action.Trim()));
        if (filter.From is { } from) query = query.Where(a => a.At >= from);
        if (filter.To is { } to) query = query.Where(a => a.At < to);

        var total = await query.CountAsync(ct);
        var items = await (
                from a in query.OrderByDescending(a => a.At).Skip(page.Skip).Take(page.Size)
                join u in db.Users on a.UserId equals u.Id into users
                from u in users.DefaultIfEmpty()
                select new AuditItem(a.Id, a.At, a.Action, a.EntityType, a.EntityId, a.UserId,
                    u != null ? u.FullName : null, u != null ? u.Email : null, a.Ip, a.ChangesJson))
            .ToListAsync(ct);
        return new PagedResult<AuditItem>(items, total, page.Number, page.Size);
    }
}
