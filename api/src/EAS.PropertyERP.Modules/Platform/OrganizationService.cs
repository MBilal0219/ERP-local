using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Platform;

/// <summary>
/// Super-admin master data: customer organizations (companies) that own tenants. Platform sessions only.
/// Delete is a soft delete and is refused while the organization still has live tenants.
/// </summary>
public sealed class OrganizationService(AppDbContext db, ITenantContext context, IAuditLogger audit, IClock clock)
{
    private Guid ActorId => context.UserId ?? Guid.Empty;

    public async Task<PagedResult<OrganizationListItem>> ListAsync(string? search, PageRequest page, CancellationToken ct = default)
    {
        var query = db.Organizations.AsNoTracking().Where(o => o.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(o => o.Name.Contains(term) || o.ContactName!.Contains(term) || o.Email!.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(o => o.Name).Skip(page.Skip).Take(page.Size)
            .Select(o => new OrganizationListItem(o.Id, o.Name, o.ContactName, o.Email, o.Phone, o.City,
                db.Tenants.Count(t => t.OrganizationId == o.Id && t.DeletedAt == null), o.CreatedAt))
            .ToListAsync(ct);
        return new PagedResult<OrganizationListItem>(items, total, page.Number, page.Size);
    }

    public async Task<OrganizationDetails> GetAsync(Guid id, CancellationToken ct = default)
    {
        var o = await FindAsync(id, ct);
        var tenants = await db.Tenants.AsNoTracking().Where(t => t.OrganizationId == id && t.DeletedAt == null).OrderBy(t => t.Name)
            .Select(t => new OrganizationTenant(t.Id, t.Name, t.Code, t.Status)).ToListAsync(ct);
        return new OrganizationDetails(o.Id, o.Name, o.LegalName, o.ContactName, o.Email, o.Phone, o.Address, o.City, o.Country,
            o.TaxNumber, o.Notes, o.CreatedAt, tenants);
    }

    public async Task<Guid> CreateAsync(SaveOrganizationCommand command, CancellationToken ct = default)
    {
        var name = command.Name.Trim();
        await EnsureNameFreeAsync(name, null, ct);
        var o = new Organization { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        Apply(o, command);
        db.Organizations.Add(o);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.OrganizationCreated, o.Id, Snapshot(o), ct);
        return o.Id;
    }

    public async Task UpdateAsync(Guid id, SaveOrganizationCommand command, CancellationToken ct = default)
    {
        var o = await FindAsync(id, ct);
        await EnsureNameFreeAsync(command.Name.Trim(), id, ct);
        var before = Snapshot(o);
        Apply(o, command);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.OrganizationUpdated, id, new { before, after = Snapshot(o) }, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var o = await FindAsync(id, ct);
        var tenants = await db.Tenants.CountAsync(t => t.OrganizationId == id && t.DeletedAt == null, ct);
        if (tenants > 0)
            throw new ProblemException(409, PlatformErrors.OrganizationInUse,
                $"This organization still has {tenants} tenant(s). Delete them or move them to another organization first.");

        o.DeletedAt = clock.UtcNow;
        o.DeletedByUserId = ActorId;
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.OrganizationDeleted, id, new { o.Name }, ct);
    }

    private async Task<Organization> FindAsync(Guid id, CancellationToken ct) =>
        await db.Organizations.FirstOrDefaultAsync(o => o.Id == id && o.DeletedAt == null, ct)
        ?? throw ProblemException.NotFound(PlatformErrors.OrganizationNotFound, "Organization not found.");

    private async Task EnsureNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Organizations.AnyAsync(o => o.Name == name && o.DeletedAt == null && o.Id != exceptId, ct))
            throw new ProblemException(409, PlatformErrors.OrganizationNameTaken, "An organization with this name already exists.");
    }

    private static void Apply(Organization o, SaveOrganizationCommand c)
    {
        o.Name = c.Name.Trim();
        (o.LegalName, o.ContactName, o.Email, o.Phone) = (Clean(c.LegalName), Clean(c.ContactName), Clean(c.Email), Clean(c.Phone));
        (o.Address, o.City, o.Country, o.TaxNumber, o.Notes) = (Clean(c.Address), Clean(c.City), Clean(c.Country), Clean(c.TaxNumber), Clean(c.Notes));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static object Snapshot(Organization o) =>
        new { o.Name, o.LegalName, o.ContactName, o.Email, o.Phone, o.Address, o.City, o.Country, o.TaxNumber };

    private Task Audit(string action, Guid organizationId, object? changes, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, null, ActorId, "Organization", organizationId, changes), ct);
}
