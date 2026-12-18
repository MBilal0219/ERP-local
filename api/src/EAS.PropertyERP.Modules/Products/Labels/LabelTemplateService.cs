using System.Text.Json;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Labels;

/// <summary>
/// Label templates (module 06b step 2): a company's label designs, copied from built-in starters or made blank, one
/// default per target type. Saves and deletes are audited and publish barcodes.changed.
/// </summary>
public sealed class LabelTemplateService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<IReadOnlyList<LabelTemplateItem>> ListAsync(CancellationToken ct = default)
    {
        var rows = await db.LabelTemplates.AsNoTracking().OrderBy(t => t.TargetType).ThenByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync(ct);
        var printed = (await db.LabelPrintLogs.AsNoTracking().Select(l => l.TemplateId).Distinct().ToListAsync(ct)).ToHashSet();
        return rows.Select(t => ToItem(t, printed.Contains(t.Id))).ToList();
    }

    public async Task<LabelTemplateItem> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw NotFound();
        return ToItem(row, await db.LabelPrintLogs.AnyAsync(l => l.TemplateId == id, ct));
    }

    public Task<Guid> CreateAsync(SaveLabelTemplateCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        Check(command);
        await EnsurePrinterAsync(command.PrinterProfileId, ct);
        if (command.StarterKey is { } key && LabelStarters.Find(key) is null)
            throw ProblemException.NotFound(LabelErrors.StarterNotFound, "That starter design does not exist.");
        var name = command.Name.Trim();
        await EnsureNameFreeAsync(name, null, ct);
        var isFirst = !await db.LabelTemplates.AnyAsync(t => t.TargetType == command.TargetType && t.IsActive, ct);
        var row = new LabelTemplate
        {
            Id = Guid.CreateVersion7(), TenantId = TenantId, StarterKey = command.StarterKey, CreatedAt = clock.UtcNow, CreatedByUserId = tenant.UserId ?? Guid.Empty,
        };
        Apply(row, command with { Name = name, IsDefault = command.IsDefault || (isFirst && command.IsActive) });
        db.LabelTemplates.Add(row);
        await ClearOtherDefaultsAsync(row, ct);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.LabelTemplateSaved, row, ct);
        return row.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SaveLabelTemplateCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        Check(command);
        await EnsurePrinterAsync(command.PrinterProfileId, ct);
        var row = await db.LabelTemplates.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw NotFound();
        var name = command.Name.Trim();
        await EnsureNameFreeAsync(name, id, ct);
        // the only active template of its kind stays the default while it is on
        if (row.IsDefault && !command.IsDefault && command.IsActive && command.TargetType == row.TargetType
            && !await db.LabelTemplates.AnyAsync(t => t.Id != id && t.TargetType == row.TargetType && t.IsActive, ct))
            command = command with { IsDefault = true };
        Apply(row, command with { Name = name, StarterKey = row.StarterKey });
        (row.UpdatedAt, row.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await ClearOtherDefaultsAsync(row, ct);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.LabelTemplateSaved, row, ct);
    }, ct);

    /// <summary>A copy named "… copy" (then "… copy 2"…), not the default.</summary>
    public Task<Guid> DuplicateAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var source = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw NotFound();
        var stem = source.Name.Length > 70 ? source.Name[..70] : source.Name;
        var names = await db.LabelTemplates.Where(t => t.Name.StartsWith(stem)).Select(t => t.Name).ToListAsync(ct);
        var name = $"{stem} copy";
        for (var n = 2; names.Contains(name, StringComparer.OrdinalIgnoreCase); n++) name = $"{stem} copy {n}";
        var row = new LabelTemplate
        {
            Id = Guid.CreateVersion7(), TenantId = TenantId, Name = name, TargetType = source.TargetType, WidthMm = source.WidthMm, HeightMm = source.HeightMm,
            Design = source.Design, StarterKey = source.StarterKey, PrinterProfileId = source.PrinterProfileId, IsDefault = false, IsActive = true, CreatedAt = clock.UtcNow,
            CreatedByUserId = tenant.UserId ?? Guid.Empty,
        };
        db.LabelTemplates.Add(row);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.LabelTemplateSaved, row, ct);
        return row.Id;
    }, ct);

    /// <summary>
    /// Removes a template. The default of its kind stays while other templates of that kind exist: make another the
    /// default first. A template that was printed with is kept (the print log names it): switch it off instead.
    /// </summary>
    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var row = await db.LabelTemplates.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw NotFound();
        if (await db.LabelPrintLogs.AnyAsync(l => l.TemplateId == id, ct))
            throw new ProblemException(409, LabelErrors.TemplatePrinted, $"{row.Name} has been printed with, so it is kept for the print log: switch it off instead.");
        if (row.IsDefault && await db.LabelTemplates.AnyAsync(t => t.Id != id && t.TargetType == row.TargetType, ct))
            throw new ProblemException(409, LabelErrors.TemplateIsDefault, $"{row.Name} is the default: make another template the default first.");
        db.LabelTemplates.Remove(row);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.LabelTemplateDeleted, row, ct);
    }, ct);

    private static void Check(SaveLabelTemplateCommand command)
    {
        if (LabelRules.Problem(command) is { } problem) throw ProblemException.BadRequest(LabelErrors.TemplateInvalid, problem);
    }

    private async Task EnsurePrinterAsync(Guid? printerId, CancellationToken ct)
    {
        if (printerId is { } id && !await db.PrinterProfiles.AnyAsync(p => p.Id == id, ct))
            throw ProblemException.NotFound(LabelErrors.PrinterNotFound, "That printer does not exist.");
    }

    private async Task EnsureNameFreeAsync(string name, Guid? id, CancellationToken ct)
    {
        if (await db.LabelTemplates.AnyAsync(t => t.Name == name && t.Id != id, ct))
            throw new ProblemException(409, LabelErrors.TemplateNameTaken, $"A template named {name} already exists.");
    }

    private async Task ClearOtherDefaultsAsync(LabelTemplate row, CancellationToken ct)
    {
        if (!row.IsDefault) return;
        var others = await db.LabelTemplates.Where(t => t.Id != row.Id && t.TargetType == row.TargetType && t.IsDefault).ToListAsync(ct);
        foreach (var o in others) o.IsDefault = false;
    }

    private static void Apply(LabelTemplate row, SaveLabelTemplateCommand c)
    {
        (row.Name, row.TargetType, row.WidthMm, row.HeightMm) = (c.Name, c.TargetType, c.WidthMm, c.HeightMm);
        (row.IsDefault, row.IsActive, row.StarterKey, row.PrinterProfileId) = (c.IsDefault && c.IsActive, c.IsActive, c.StarterKey, c.PrinterProfileId);
        row.Design = JsonSerializer.Serialize(c.Design, LabelRules.Json);
    }

    private Task WriteAuditAsync(string action, LabelTemplate row, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, tenant.UserId ?? Guid.Empty, "LabelTemplate", row.Id,
            new { row.Name, TargetType = row.TargetType.ToString(), row.WidthMm, row.HeightMm, row.IsDefault, row.IsActive }), ct);

    public static LabelTemplateItem ToItem(LabelTemplate t, bool printed = false) => new(
        t.Id, t.Name, t.TargetType, t.WidthMm, t.HeightMm,
        JsonSerializer.Deserialize<LabelDesign>(t.Design, LabelRules.Json) ?? new LabelDesign(new LabelSheet(), []),
        t.StarterKey, t.IsDefault, t.IsActive, t.CreatedAt, t.UpdatedAt, t.PrinterProfileId, printed);

    private static ProblemException NotFound() => ProblemException.NotFound(LabelErrors.TemplateNotFound, "This label template does not exist.");
}
