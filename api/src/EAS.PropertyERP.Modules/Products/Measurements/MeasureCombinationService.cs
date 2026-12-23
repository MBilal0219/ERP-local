using System.Globalization;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Measurements;

/// <summary>
/// The Measurement Designer (eas-accounts' Inventory Measurement Designer, on our units of measure): templates made once —
/// Single (one unit), Dual (count × size, than × gaz) or Structured (carton → box → pcs) — that a product picks to get its
/// units. The key is permanent, one template is the default for new products, and one products use cannot be deleted.
/// </summary>
public sealed partial class MeasureCombinationService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    public const int MaxLevels = 6;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<MeasureCombinationItem>> ListAsync(CancellationToken ct = default)
    {
        var combos = await db.MeasureCombinations.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct);
        var levels = await db.MeasureCombinationLevels.AsNoTracking().OrderBy(l => l.SortOrder).ToListAsync(ct);
        var units = await db.MeasureUnits.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Code, ct);
        var counts = await db.Products.Where(p => p.MeasureCombinationId != null).GroupBy(p => p.MeasureCombinationId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return combos.Select(c =>
        {
            var own = levels.Where(l => l.CombinationId == c.Id)
                .Select(l => new MeasureLevelItem(l.Caption, l.UnitId, l.UnitId is { } u ? units.GetValueOrDefault(u) : null, l.Qty, l.IsRateUnit, l.AllowTransaction)).ToList();
            return new MeasureCombinationItem(c.Id, c.Name, c.Key, c.Description, c.Mode, c.IsDefault, c.IsActive, counts.GetValueOrDefault(c.Id),
                own[^1].UnitId!.Value, Summary(c.Mode, own), own);
        }).ToList();
    }

    public async Task<MeasureCombinationItem> GetAsync(Guid id, CancellationToken ct = default) =>
        (await ListAsync(ct)).FirstOrDefault(c => c.Id == id) ?? throw NotFound();

    public Task<Guid> CreateAsync(SaveMeasureCombinationCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var combo = new MeasureCombination { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(combo, c, isNew: true, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MeasureCombinationCreated, TenantId, ActorId, "MeasureCombination", combo.Id, Snapshot(c)), ct);
        return combo.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveMeasureCombinationCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var combo = await db.MeasureCombinations.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        var before = await GetAsync(id, ct);
        await ApplyAsync(combo, c, isNew: false, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MeasureCombinationUpdated, TenantId, ActorId, "MeasureCombination", id,
            new { before = new { before.Name, before.Mode, before.Summary }, after = Snapshot(c) }), ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var combo = await db.MeasureCombinations.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        var used = await db.Products.CountAsync(p => p.MeasureCombinationId == id, ct);
        if (used > 0)
            throw new ProblemException(409, ProductErrors.MeasureInUse, $"{used} product{(used == 1 ? " uses" : "s use")} {combo.Name}. Switch it off instead of deleting it.");
        db.MeasureCombinations.Remove(combo);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.MeasureCombinationDeleted, TenantId, ActorId, "MeasureCombination", id, new { combo.Name, combo.Key }), ct);
    }, ct);

    // ------------------------------------------------------------------ rules

    private async Task ApplyAsync(MeasureCombination combo, SaveMeasureCombinationCommand c, bool isNew, CancellationToken ct)
    {
        var name = Clean(c.Name) ?? throw Invalid("Enter the combination name, e.g. Carton to Piece.");
        if (name.Length > 80) throw Invalid("The name can be at most 80 characters.");
        var key = (Clean(c.Key) ?? "").ToUpperInvariant().Replace(' ', '_');
        if (!isNew && key != combo.Key) throw Invalid("The combination key is permanent and cannot be changed.");
        if (!KeyPattern().IsMatch(key)) throw Invalid("The key is 2 to 40 capital letters, digits or _ (e.g. CARTON_PIECE).");
        if (!Enum.IsDefined(c.Mode)) throw Invalid("Choose the mode: Single, Dual or Structured.");
        if (c.IsDefault && !c.IsActive) throw Invalid("A switched-off combination cannot be the default.");
        if (await db.MeasureCombinations.AnyAsync(x => x.Id != combo.Id && x.Name == name, ct))
            throw new ProblemException(409, ProductErrors.MeasureNameTaken, $"{name} already exists.");
        if (isNew && await db.MeasureCombinations.AnyAsync(x => x.Key == key, ct))
            throw new ProblemException(409, ProductErrors.MeasureNameTaken, $"The key {key} is taken.");

        var units = await db.MeasureUnits.AsNoTracking().ToDictionaryAsync(u => u.Id, ct);
        var levels = PlanLevels(c.Mode, c.Levels ?? [], units);
        if (!isNew && combo.Mode != c.Mode && await db.Products.AnyAsync(p => p.MeasureCombinationId == combo.Id, ct))
            throw new ProblemException(409, ProductErrors.MeasureInUse, "Products use this combination, so its mode cannot change.");

        (combo.Name, combo.Key, combo.Description, combo.Mode, combo.IsActive) = (name, key, Clean(c.Description), c.Mode, c.IsActive);
        if (combo.Description is { Length: > 200 }) throw Invalid("The description can be at most 200 characters.");
        if (c.IsDefault && !combo.IsDefault)
        {
            await db.MeasureCombinations.Where(x => x.IsDefault).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDefault, false), ct);
        }
        combo.IsDefault = c.IsDefault;
        if (isNew) db.MeasureCombinations.Add(combo);
        else db.MeasureCombinationLevels.RemoveRange(await db.MeasureCombinationLevels.Where(l => l.CombinationId == combo.Id).ToListAsync(ct));
        for (var i = 0; i < levels.Count; i++)
        {
            var l = levels[i];
            db.MeasureCombinationLevels.Add(new MeasureCombinationLevel
            {
                Id = Uuid.New(), CombinationId = combo.Id, SortOrder = i, Caption = l.Caption, UnitId = l.UnitId, Qty = l.Qty,
                IsRateUnit = l.IsRateUnit, AllowTransaction = l.AllowTransaction,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The levels a mode takes, cleaned; the last level is always the base (stock) unit.</summary>
    internal static List<SaveMeasureLevel> PlanLevels(MeasureMode mode, IReadOnlyList<SaveMeasureLevel> input, IReadOnlyDictionary<Guid, MeasureUnit> units)
    {
        var count = input.Count;
        switch (mode)
        {
            case MeasureMode.Single when count != 1: throw Invalid("Single takes exactly one unit.");
            case MeasureMode.Dual when count != 2: throw Invalid("Dual takes two levels: the count (e.g. Than) and the size unit (e.g. Gaz).");
            case MeasureMode.Structured when count is < 2 or > MaxLevels: throw Invalid($"Structured takes 2 to {MaxLevels} levels, the base unit last.");
        }
        if (input.Count(l => l.IsRateUnit) > 1) throw Invalid("Only one level can be the rate unit.");

        var planned = new List<SaveMeasureLevel>();
        for (var i = 0; i < count; i++)
        {
            var l = input[i];
            var isBase = i == count - 1;
            MeasureUnit? unit = null;
            if (l.UnitId is { } uid && !units.TryGetValue(uid, out unit)) throw Invalid("Choose each unit from the units of measure.");
            var caption = Clean(l.Caption) ?? unit?.Code ?? throw Invalid($"Level {i + 1}: enter its name or choose a unit.");
            if (caption.Length > 60) throw Invalid($"{caption}: a level name is at most 60 characters.");
            if (isBase && unit is null) throw Invalid($"{caption}: the last level is the base (stock) unit; choose it from the units of measure.");
            if (mode == MeasureMode.Dual && !isBase && unit is not null)
                throw Invalid($"{caption}: the count of a dual measurement is a name (e.g. THAN), not a unit of measure; each line types its size.");
            if (unit is null && units.Values.Any(u => string.Equals(u.Code, caption, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Name, caption, StringComparison.OrdinalIgnoreCase)))
                throw Invalid($"{caption} is a unit of measure: choose it as the unit, or give the level another name.");

            decimal? qty = null;
            if (mode == MeasureMode.Structured && !isBase)
            {
                if (l.Qty is not > 0) throw Invalid($"{caption}: enter how many of the next level one holds (above 0).");
                qty = l.Qty;
            }
            else if (mode == MeasureMode.Dual && !isBase)
            {
                if (l.Qty is <= 0) throw Invalid($"{caption}: the usual size is above 0 (or empty).");
                qty = l.Qty;
            }
            planned.Add(new SaveMeasureLevel(caption, unit?.Id, qty, l.IsRateUnit, isBase || l.AllowTransaction));
        }

        if (planned.GroupBy(l => l.Caption, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } dc) throw Invalid($"{dc.Key} is listed twice.");
        if (mode == MeasureMode.Structured)
        {
            var baseUnit = units[planned[^1].UnitId!.Value];
            if (planned.Where(l => l.UnitId is not null).GroupBy(l => l.UnitId).FirstOrDefault(g => g.Count() > 1) is { } du)
                throw Invalid($"{units[du.Key!.Value].Code} is listed twice.");
            if (planned.FirstOrDefault(l => l.UnitId is { } u && units[u].Group != baseUnit.Group) is { } other)
                throw Invalid($"{other.Caption} is not a {baseUnit.Group.ToString().ToLowerInvariant()} unit like {baseUnit.Code}; every level converts to the base unit.");
        }
        return planned;
    }

    /// <summary>"1 Carton = 12 Box · 1 Box = 10 Pcs", "Than × Gaz (usual 300)", "Pcs".</summary>
    private static string Summary(MeasureMode mode, IReadOnlyList<MeasureLevelItem> levels) => mode switch
    {
        MeasureMode.Single => Name(levels[0]),
        MeasureMode.Dual => $"{Name(levels[0])} × {Name(levels[1])}" + (levels[0].Qty is { } q ? $" (usual {Qty(q)})" : ""),
        _ => string.Join(" · ", levels.Take(levels.Count - 1).Select((l, i) => $"1 {Name(l)} = {Qty(l.Qty ?? 0)} {Name(levels[i + 1])}")),
    };

    private static string Name(MeasureLevelItem l) => l.UnitCode ?? l.Caption;
    private static string Qty(decimal q) => q.ToString("0.##########", CultureInfo.InvariantCulture);
    private static object Snapshot(SaveMeasureCombinationCommand c) => new { c.Name, c.Key, c.Mode, c.IsDefault, c.IsActive, Levels = c.Levels.Select(l => new { l.Caption, l.UnitId, l.Qty }) };
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.MeasureInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(ProductErrors.MeasureNotFound, "Measurement combination not found.");

    [GeneratedRegex("^[A-Z0-9_]{2,40}$")]
    private static partial Regex KeyPattern();
}
