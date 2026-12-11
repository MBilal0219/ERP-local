using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Units;

/// <summary>
/// Units of measure (ERP module 05, eas-accounts M172 rules). Each unit is defined by another unit of its group and saved
/// with a fixed factor to the group's smallest unit, so redefining KG never changes Ton. A tenant without units gets the
/// standard set the first time the list is read. The group's smallest unit cannot change group, be switched off or deleted.
/// </summary>
public sealed class UnitService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<UnitItem>> ListAsync(CancellationToken ct = default)
    {
        await EnsureDefaultsAsync(ct);
        var rows = await db.MeasureUnits.AsNoTracking().ToListAsync(ct);
        return Project(rows).OrderBy(u => u.Group).ThenBy(u => u.SortOrder).ThenBy(u => u.Name).ToList();
    }

    public async Task<UnitItem> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (!await db.MeasureUnits.AnyAsync(u => u.Id == id, ct)) throw NotFound();
        var rows = await db.MeasureUnits.AsNoTracking().ToListAsync(ct);
        return Project(rows).Single(u => u.Id == id);
    }

    public Task<Guid> CreateAsync(SaveUnitCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        await EnsureDefaultsAsync(ct);
        var unit = new MeasureUnit { Id = Uuid.New(), Group = command.Group, IsGroupBase = false, CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(unit, command, ct);
        db.MeasureUnits.Add(unit);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MeasureUnitCreated, TenantId, ActorId, "MeasureUnit", unit.Id, Snapshot(unit)), ct);
        return unit.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveUnitCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var unit = await db.MeasureUnits.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw NotFound();
        var before = Snapshot(unit);
        if (command.Group != unit.Group)
        {
            if (unit.IsGroupBase)
                throw new ProblemException(409, ProductErrors.UnitBaseLocked, $"{unit.Name} is the smallest unit of its group; its group cannot change.");
            if (await db.MeasureUnits.AnyAsync(u => u.DefUnitId == id, ct))
                throw new ProblemException(409, ProductErrors.UnitInUse, "Other units are defined by this one, so its group cannot change.");
        }
        if (unit.IsGroupBase && !command.IsActive)
            throw new ProblemException(409, ProductErrors.UnitBaseLocked, $"{unit.Name} is the smallest unit of its group and cannot be switched off.");
        unit.Group = command.Group;
        await ApplyAsync(unit, command, ct);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MeasureUnitUpdated, TenantId, ActorId, "MeasureUnit", id, new { before, after = Snapshot(unit) }), ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var unit = await db.MeasureUnits.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw NotFound();
        if (unit.IsGroupBase)
            throw new ProblemException(409, ProductErrors.UnitBaseLocked, $"{unit.Name} is the smallest unit of its group and cannot be deleted.");
        if (await db.MeasureUnits.AnyAsync(u => u.DefUnitId == id, ct))
            throw new ProblemException(409, ProductErrors.UnitInUse, "Other units are defined by this one. Switch it off instead of deleting it.");
        db.MeasureUnits.Remove(unit);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MeasureUnitDeleted, TenantId, ActorId, "MeasureUnit", id, Snapshot(unit)), ct);
    }, ct);

    private async Task ApplyAsync(MeasureUnit unit, SaveUnitCommand c, CancellationToken ct)
    {
        var name = c.Name.Trim();
        var code = c.Code.Trim();
        if (name.Length == 0 || code.Length == 0) throw Invalid("Enter the unit name and the short name.");
        if (!Enum.IsDefined(c.Group)) throw Invalid("Choose the unit group.");
        // Names and short names share one space: "KG" may not be another unit's name either (SQL comparison ignores case).
        if (await db.MeasureUnits.AnyAsync(u => u.Id != unit.Id && (u.Code == code || u.Name == name || u.Code == name || u.Name == code), ct))
            throw new ProblemException(409, ProductErrors.UnitNameTaken, "A unit with this name or short name already exists.");

        unit.Name = name;
        unit.Code = code;
        unit.SortOrder = c.SortOrder ?? (unit.SortOrder == 0 ? 100 : unit.SortOrder);
        if (unit.IsGroupBase)
        {
            // The group's smallest unit: always 1 of itself, never overridden, always on.
            (unit.DefQty, unit.DefUnitId, unit.GroupFactor, unit.AllowItemOverride, unit.AllowLineOverride, unit.IsActive) = (1, null, 1, false, false, true);
            return;
        }

        if (c.DefQty <= 0) throw Invalid("Enter how many of the other unit make 1 of this unit (above 0).");
        if (c.DefUnitId is not { } defId || defId == unit.Id) throw Invalid("Choose the unit it is defined by (another unit of the same group).");
        var definer = await db.MeasureUnits.AsNoTracking().FirstOrDefaultAsync(u => u.Id == defId, ct);
        if (definer is null || definer.Group != c.Group) throw Invalid("Choose the unit it is defined by (another unit of the same group).");
        var factor = Math.Round(c.DefQty * definer.GroupFactor, 10);
        if (factor <= 0) throw Invalid("The factor is too small.");

        (unit.DefQty, unit.DefUnitId, unit.GroupFactor) = (c.DefQty, defId, factor);
        (unit.AllowItemOverride, unit.AllowLineOverride, unit.IsActive) = (c.AllowItemOverride, c.AllowLineOverride, c.IsActive);
    }

    /// <summary>A tenant with no units yet gets the standard set (only then: a unit the tenant deleted stays deleted).</summary>
    internal Task EnsureDefaultsAsync(CancellationToken ct) => db.InTransactionAsync(async () =>
    {
        if (await db.MeasureUnits.AnyAsync(ct)) return;
        await AccountsLock.AcquireAsync(db, TenantId, "units-defaults", ct);
        if (await db.MeasureUnits.AnyAsync(ct)) return;

        var byCode = new Dictionary<string, MeasureUnit>();
        foreach (var s in StandardUnits.All)
        {
            var definer = s.DefCode is null ? null : byCode[s.DefCode];
            var unit = new MeasureUnit
            {
                Id = Uuid.New(), Group = s.Group, Name = s.Name, Code = s.Code, DefQty = s.DefQty, DefUnitId = definer?.Id,
                GroupFactor = definer is null ? 1 : Math.Round(s.DefQty * definer.GroupFactor, 10), IsGroupBase = definer is null,
                AllowItemOverride = s.ItemOverride, AllowLineOverride = s.ItemOverride, IsSystem = true, SortOrder = s.SortOrder,
                CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
            };
            byCode[s.Code] = unit;
            db.MeasureUnits.Add(unit);
        }
        await db.SaveChangesAsync(ct);
    }, ct);

    private static IEnumerable<UnitItem> Project(IReadOnlyList<MeasureUnit> rows)
    {
        var byId = rows.ToDictionary(u => u.Id);
        var bases = rows.Where(u => u.IsGroupBase).ToDictionary(u => u.Group, u => u.Code);
        var definers = rows.Where(u => u.DefUnitId is not null).Select(u => u.DefUnitId!.Value).ToHashSet();
        foreach (var u in rows)
        {
            var defCode = u.DefUnitId is { } d && byId.TryGetValue(d, out var def) ? def.Code : null;
            var definition = defCode is null ? $"1 {u.Code} (smallest unit)" : $"1 {u.Code} = {Qty(u.DefQty)} {defCode}";
            yield return new UnitItem(u.Id, u.Group, u.Name, u.Code, u.DefQty, u.DefUnitId, defCode, u.GroupFactor, bases.GetValueOrDefault(u.Group, ""),
                definition, u.IsGroupBase, u.AllowItemOverride, u.AllowLineOverride, u.IsSystem, u.SortOrder, u.IsActive, definers.Contains(u.Id));
        }
    }

    /// <summary>1000, 0.1215, 3.785411784: no trailing zeros.</summary>
    private static string Qty(decimal q) => q.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture);

    private static object Snapshot(MeasureUnit u) =>
        new { u.Group, u.Name, u.Code, u.DefQty, u.DefUnitId, u.GroupFactor, u.AllowItemOverride, u.AllowLineOverride, u.IsActive };

    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.UnitInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(ProductErrors.UnitNotFound, "Unit not found.");
}
