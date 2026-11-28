using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Live;
using EAS.PropertyERP.Core.Properties;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Properties;

/// <summary>
/// M04 — plazas and their units (shops, offices, apartments) of the CURRENT tenant. Every query is scoped by the
/// "Tenant" filter + RLS; ids of other tenants → 404. Deletes are soft; a plaza with units cannot be deleted.
/// </summary>
public sealed class PropertyService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock, ILiveNotifier live)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;
    private IQueryable<Plaza> Plazas => db.Plazas.Where(p => p.DeletedAt == null);
    private IQueryable<Unit> Units => db.Units.Where(u => u.DeletedAt == null);

    public async Task<IReadOnlyList<PlazaItem>> ListPlazasAsync(CancellationToken ct = default)
    {
        var plazas = await Plazas.AsNoTracking().OrderBy(p => p.Name).ToListAsync(ct);
        var units = await Units.AsNoTracking().Select(u => new { u.PlazaId, u.Status, u.MonthlyRent }).ToListAsync(ct);
        return plazas.Select(p => Map(p, units.Where(u => u.PlazaId == p.Id).Select(u => (u.Status, u.MonthlyRent)).ToList())).ToList();
    }

    public async Task<PlazaItem> GetPlazaAsync(Guid id, CancellationToken ct = default)
    {
        var plaza = await FindPlazaAsync(id, ct);
        var units = await Units.Where(u => u.PlazaId == id).Select(u => new { u.Status, u.MonthlyRent }).ToListAsync(ct);
        return Map(plaza, units.Select(u => (u.Status, u.MonthlyRent)).ToList());
    }

    public async Task<PropertySummary> SummaryAsync(CancellationToken ct = default)
    {
        var plazas = await Plazas.CountAsync(ct);
        var units = await Units.Select(u => new { u.Status, u.MonthlyRent }).ToListAsync(ct);
        int Count(UnitStatus s) => units.Count(u => u.Status == s);
        return new PropertySummary(plazas, units.Count, Count(UnitStatus.Available), Count(UnitStatus.Rented), Count(UnitStatus.Sold),
            Count(UnitStatus.Reserved), units.Where(u => u.Status == UnitStatus.Rented).Sum(u => u.MonthlyRent ?? 0));
    }

    public async Task<Guid> CreatePlazaAsync(SavePlazaCommand command, CancellationToken ct = default)
    {
        var max = await db.Tenants.Where(t => t.Id == TenantId).Select(t => t.MaxPlazas).FirstAsync(ct);
        if (max is not null && await Plazas.CountAsync(ct) >= max)
            throw new ProblemException(409, PropertyErrors.MaxPlazasReached, $"Your plan allows {max} plazas. Contact EAS to raise the limit.");
        await EnsurePlazaNameFreeAsync(command.Name.Trim(), null, ct);

        var plaza = new Plaza { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        Apply(plaza, command);
        db.Plazas.Add(plaza);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.PlazaCreated, "Plaza", plaza.Id, new { plaza.Name, plaza.City }, ct);
        return plaza.Id;
    }

    public async Task UpdatePlazaAsync(Guid id, SavePlazaCommand command, CancellationToken ct = default)
    {
        var plaza = await FindPlazaAsync(id, ct);
        await EnsurePlazaNameFreeAsync(command.Name.Trim(), id, ct);
        var before = new { plaza.Name, plaza.Code, plaza.Address, plaza.City, plaza.Floors };
        Apply(plaza, command);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.PlazaUpdated, "Plaza", id, new { before, after = new { plaza.Name, plaza.Code, plaza.Address, plaza.City, plaza.Floors } }, ct);
    }

    public async Task DeletePlazaAsync(Guid id, CancellationToken ct = default)
    {
        var plaza = await FindPlazaAsync(id, ct);
        var units = await Units.CountAsync(u => u.PlazaId == id, ct);
        if (units > 0)
            throw new ProblemException(409, PropertyErrors.PlazaInUse, $"This plaza still has {units} shop(s)/unit(s). Delete them first.");
        plaza.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.PlazaDeleted, "Plaza", id, new { plaza.Name }, ct);
    }

    public async Task<IReadOnlyList<UnitItem>> ListUnitsAsync(Guid plazaId, CancellationToken ct = default)
    {
        var plaza = await FindPlazaAsync(plazaId, ct);
        var units = await Units.AsNoTracking().Where(u => u.PlazaId == plazaId).OrderBy(u => u.Floor).ThenBy(u => u.UnitNo).ToListAsync(ct);
        return units.Select(u => Map(u, plaza.Name)).ToList();
    }

    public async Task<UnitItem> GetUnitAsync(Guid id, CancellationToken ct = default)
    {
        var unit = await FindUnitAsync(id, ct);
        return Map(unit, await Plazas.Where(p => p.Id == unit.PlazaId).Select(p => p.Name).FirstAsync(ct));
    }

    public async Task<Guid> CreateUnitAsync(Guid plazaId, SaveUnitCommand command, CancellationToken ct = default)
    {
        await FindPlazaAsync(plazaId, ct);
        var max = await db.Tenants.Where(t => t.Id == TenantId).Select(t => t.MaxUnits).FirstAsync(ct);
        if (max is not null && await Units.CountAsync(ct) >= max)
            throw new ProblemException(409, PropertyErrors.MaxUnitsReached, $"Your plan allows {max} units. Contact EAS to raise the limit.");
        await EnsureUnitNoFreeAsync(plazaId, command.UnitNo.Trim(), null, ct);

        var unit = new Unit { Id = Uuid.New(), PlazaId = plazaId, CreatedAt = clock.UtcNow };
        Apply(unit, command);
        db.Units.Add(unit);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.UnitCreated, "Unit", unit.Id, new { unit.UnitNo, unit.Type, unit.Status }, ct);
        return unit.Id;
    }

    public async Task UpdateUnitAsync(Guid id, SaveUnitCommand command, CancellationToken ct = default)
    {
        var unit = await FindUnitAsync(id, ct);
        await EnsureUnitNoFreeAsync(unit.PlazaId, command.UnitNo.Trim(), id, ct);
        var before = new { unit.UnitNo, unit.Status, unit.MonthlyRent, unit.SalePrice, unit.OccupantName };
        Apply(unit, command);
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.UnitUpdated, "Unit", id, new { before, after = new { unit.UnitNo, unit.Status, unit.MonthlyRent, unit.SalePrice, unit.OccupantName } }, ct);
    }

    public async Task DeleteUnitAsync(Guid id, CancellationToken ct = default)
    {
        var unit = await FindUnitAsync(id, ct);
        unit.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await Audit(AuditActions.UnitDeleted, "Unit", id, new { unit.UnitNo }, ct);
    }

    private async Task<Plaza> FindPlazaAsync(Guid id, CancellationToken ct) =>
        await Plazas.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw ProblemException.NotFound(PropertyErrors.PlazaNotFound, "Plaza not found.");

    private async Task<Unit> FindUnitAsync(Guid id, CancellationToken ct) =>
        await Units.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw ProblemException.NotFound(PropertyErrors.UnitNotFound, "Shop / unit not found.");

    private async Task EnsurePlazaNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (await Plazas.AnyAsync(p => p.Name == name && p.Id != exceptId, ct))
            throw new ProblemException(409, PropertyErrors.PlazaNameTaken, "A plaza with this name already exists.");
    }

    private async Task EnsureUnitNoFreeAsync(Guid plazaId, string unitNo, Guid? exceptId, CancellationToken ct)
    {
        if (await Units.AnyAsync(u => u.PlazaId == plazaId && u.UnitNo == unitNo && u.Id != exceptId, ct))
            throw new ProblemException(409, PropertyErrors.UnitNoTaken, "This plaza already has a shop / unit with this number.");
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Apply(Plaza p, SavePlazaCommand c)
    {
        p.Name = c.Name.Trim();
        (p.Code, p.Address, p.City, p.Floors, p.Notes) = (Clean(c.Code), Clean(c.Address), Clean(c.City), c.Floors, Clean(c.Notes));
    }

    private static void Apply(Unit u, SaveUnitCommand c)
    {
        u.UnitNo = c.UnitNo.Trim();
        (u.Floor, u.Type, u.Status, u.AreaSqFt) = (Clean(c.Floor), c.Type, c.Status, c.AreaSqFt);
        (u.MonthlyRent, u.SalePrice, u.OccupantName, u.Notes) = (c.MonthlyRent, c.SalePrice, Clean(c.OccupantName), Clean(c.Notes));
    }

    private static PlazaItem Map(Plaza p, IReadOnlyList<(UnitStatus Status, decimal? Rent)> units)
    {
        int Count(UnitStatus s) => units.Count(u => u.Status == s);
        return new PlazaItem(p.Id, p.Name, p.Code, p.Address, p.City, p.Floors, p.Notes, p.CreatedAt, units.Count,
            Count(UnitStatus.Available), Count(UnitStatus.Rented), Count(UnitStatus.Sold), Count(UnitStatus.Reserved),
            units.Where(u => u.Status == UnitStatus.Rented).Sum(u => u.Rent ?? 0));
    }

    private static UnitItem Map(Unit u, string plazaName) =>
        new(u.Id, u.PlazaId, plazaName, u.UnitNo, u.Floor, u.Type, u.Status, u.AreaSqFt, u.MonthlyRent, u.SalePrice, u.OccupantName, u.Notes);

    /// <summary>Every write audits after SaveChanges, then tells live clients (plazas list, plaza detail, dashboard).</summary>
    private async Task Audit(string action, string entity, Guid id, object changes, CancellationToken ct)
    {
        await audit.WriteAsync(new AuditEntry(action, TenantId, ActorId, entity, id, changes), ct);
        await live.PublishWithDashboardAsync(TenantId, LiveTopics.PlazasChanged, id, ct);
    }
}
