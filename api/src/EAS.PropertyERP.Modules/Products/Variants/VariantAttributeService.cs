using System.Text;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Variants;

/// <summary>
/// The company's variant attributes and their values (Colour: Red, Blue; Size: 1/2", 3/4"), made once and used by every
/// product's variants (module 06, variants under one product). A value some variant uses is switched off, never removed;
/// an attribute any variant uses cannot be deleted.
/// </summary>
public sealed class VariantAttributeService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    public const int MaxValues = 200;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();
    private Guid ActorId => tenant.UserId ?? Guid.Empty;

    public async Task<IReadOnlyList<VariantAttributeItem>> ListAsync(CancellationToken ct = default)
    {
        var attributes = await db.VariantAttributes.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Name).ToListAsync(ct);
        var values = await db.VariantAttributeValues.AsNoTracking().ToListAsync(ct);
        var usedValues = (await db.ProductVariantValues.Select(v => v.ValueId).Distinct().ToListAsync(ct)).ToHashSet();
        var products = await (from vv in db.ProductVariantValues
                              join v in db.ProductVariants on vv.VariantId equals v.Id
                              group v.ProductId by vv.AttributeId into g
                              select new { g.Key, Count = g.Distinct().Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return attributes.Select(a => new VariantAttributeItem(a.Id, a.Name, a.SortOrder, a.IsActive, products.GetValueOrDefault(a.Id),
            values.Where(v => v.AttributeId == a.Id).OrderBy(v => v.SortOrder).ThenBy(v => v.Value)
                .Select(v => new VariantValueItem(v.Id, v.Value, v.Code, v.SortOrder, v.IsActive, usedValues.Contains(v.Id))).ToList())).ToList();
    }

    public async Task<VariantAttributeItem> GetAsync(Guid id, CancellationToken ct = default) =>
        (await ListAsync(ct)).FirstOrDefault(a => a.Id == id) ?? throw NotFound();

    public Task<Guid> CreateAsync(SaveVariantAttributeCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var attribute = new VariantAttribute { Id = Uuid.New(), CreatedAt = clock.UtcNow, CreatedByUserId = ActorId };
        await ApplyAsync(attribute, c, isNew: true, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.VariantAttributeCreated, TenantId, ActorId, "VariantAttribute", attribute.Id, Snapshot(c)), ct);
        return attribute.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveVariantAttributeCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var attribute = await db.VariantAttributes.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw NotFound();
        var before = await GetAsync(id, ct);
        await ApplyAsync(attribute, c, isNew: false, ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.VariantAttributeUpdated, TenantId, ActorId, "VariantAttribute", id,
            new { before = new { before.Name, Values = before.Values.Select(v => $"{v.Value} ({v.Code})") }, after = Snapshot(c) }), ct);
    }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var attribute = await db.VariantAttributes.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw NotFound();
        if (await db.ProductVariantValues.AnyAsync(v => v.AttributeId == id, ct))
            throw new ProblemException(409, ProductErrors.VariantAttributeInUse, $"Products have {attribute.Name} variants. Switch it off instead of deleting it.");
        db.VariantAttributes.Remove(attribute);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.VariantAttributeDeleted, TenantId, ActorId, "VariantAttribute", id, new { attribute.Name }), ct);
    }, ct);

    // ------------------------------------------------------------------ rules

    private async Task ApplyAsync(VariantAttribute attribute, SaveVariantAttributeCommand c, bool isNew, CancellationToken ct)
    {
        var name = Clean(c.Name) ?? throw Invalid("Enter the attribute name, e.g. Colour or Size.");
        if (name.Length > 60) throw Invalid("The name can be at most 60 characters.");
        if (await db.VariantAttributes.AnyAsync(a => a.Name == name && a.Id != attribute.Id, ct)) throw Invalid($"{name} already exists.");
        if (c.Values.Count > MaxValues) throw Invalid($"An attribute can have at most {MaxValues} values.");

        var existing = isNew ? [] : await db.VariantAttributeValues.Where(v => v.AttributeId == attribute.Id).ToListAsync(ct);
        var used = isNew ? [] : (await db.ProductVariantValues.Where(v => v.AttributeId == attribute.Id).Select(v => v.ValueId).Distinct().ToListAsync(ct)).ToHashSet();

        var planned = new List<(VariantAttributeValue? Row, string Value, string Code, bool IsActive)>();
        foreach (var v in c.Values)
        {
            var value = Clean(v.Value) ?? throw Invalid("A value cannot be empty.");
            if (value.Length > 60) throw Invalid($"{value}: a value can be at most 60 characters.");
            var code = (Clean(v.Code) ?? CodeOf(value)).ToUpperInvariant();
            if (code.Length is 0 or > 10 || !code.All(char.IsAsciiLetterOrDigit))
                throw Invalid($"{value}: the code must be 1 to 10 letters or digits (it goes into SKUs and barcodes).");
            VariantAttributeValue? row = null;
            if (v.Id is { } vid) row = existing.FirstOrDefault(e => e.Id == vid) ?? throw Invalid($"{value}: this value is not one of {name}'s.");
            planned.Add((row, value, code, v.IsActive));
        }
        if (planned.GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } dv) throw Invalid($"{dv.Key} is listed twice.");
        if (planned.GroupBy(p => p.Code).FirstOrDefault(g => g.Count() > 1) is { } dc) throw Invalid($"Two values have the code {dc.Key}; give one another code.");

        var keptIds = planned.Where(p => p.Row is not null).Select(p => p.Row!.Id).ToHashSet();
        if (existing.FirstOrDefault(e => !keptIds.Contains(e.Id) && used.Contains(e.Id)) is { } gone)
            throw new ProblemException(409, ProductErrors.VariantAttributeInUse, $"{gone.Value} is used by product variants. Switch it off instead of removing it.");

        attribute.Name = name;
        attribute.IsActive = c.IsActive;
        attribute.SortOrder = c.SortOrder ?? (isNew ? (await db.VariantAttributes.MaxAsync(a => (int?)a.SortOrder, ct) ?? 0) + 1 : attribute.SortOrder);
        if (isNew) db.VariantAttributes.Add(attribute);

        // Removed values first, then codes and names are freed before others take them (unique per attribute).
        db.VariantAttributeValues.RemoveRange(existing.Where(e => !keptIds.Contains(e.Id)));
        foreach (var e in existing.Where(e => keptIds.Contains(e.Id))) (e.Value, e.Code) = ($"~{e.Id:N}", "~" + e.Id.ToString("N")[^9..]);   // ids are time-ordered: the end differs
        await db.SaveChangesAsync(ct);
        for (var i = 0; i < planned.Count; i++)
        {
            var p = planned[i];
            var row = p.Row ?? new VariantAttributeValue { Id = Uuid.New(), AttributeId = attribute.Id };
            if (p.Row is null) db.VariantAttributeValues.Add(row);
            (row.Value, row.Code, row.SortOrder, row.IsActive) = (p.Value, p.Code, i, p.IsActive);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A short code from a value: its letters and digits, upper case, at most 10 ("1/2\"" → "12", "Light blue" → "LIGHTBLUE").</summary>
    public static string CodeOf(string value)
    {
        var sb = new StringBuilder();
        foreach (var ch in value.Where(char.IsAsciiLetterOrDigit))
        {
            sb.Append(char.ToUpperInvariant(ch));
            if (sb.Length == 10) break;
        }
        return sb.ToString();
    }

    private static object Snapshot(SaveVariantAttributeCommand c) => new { c.Name, c.IsActive, Values = c.Values.Select(v => v.Value) };
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static ProblemException Invalid(string message) => ProblemException.BadRequest(ProductErrors.VariantAttributeInvalid, message);
    private static ProblemException NotFound() => ProblemException.NotFound(ProductErrors.VariantAttributeNotFound, "Attribute not found.");
}
