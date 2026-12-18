using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Labels;

/// <summary>
/// Printer profiles (module 06b step 3 §6): one per printer, per branch or for all. One default per branch (and one for
/// all branches); a print starts with the template's printer, else the branch's default, else the all-branches default.
/// </summary>
public sealed class PrinterProfileService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    public static readonly IReadOnlyList<int> Dpis = [203, 300, 600];
    public const decimal MaxOffsetMm = 10;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<IReadOnlyList<PrinterProfileItem>> ListAsync(CancellationToken ct = default)
    {
        var rows = await db.PrinterProfiles.AsNoTracking().OrderByDescending(p => p.IsActive).ThenBy(p => p.Name).ToListAsync(ct);
        var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        return rows.Select(p => ToItem(p, p.BranchId is { } b && branches.TryGetValue(b, out var n) ? n : null)).ToList();
    }

    public async Task<PrinterProfileItem> GetAsync(Guid id, CancellationToken ct = default) =>
        (await ListAsync(ct)).FirstOrDefault(p => p.Id == id) ?? throw NotFound();

    public Task<Guid> CreateAsync(SavePrinterProfileCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        command = await CheckAsync(command, null, ct);
        var first = !await db.PrinterProfiles.AnyAsync(p => p.BranchId == command.BranchId && p.IsActive, ct);
        var row = new PrinterProfile { Id = Guid.CreateVersion7(), TenantId = TenantId, CreatedAt = clock.UtcNow, CreatedByUserId = tenant.UserId ?? Guid.Empty };
        Apply(row, command with { IsDefault = command.IsDefault || (first && command.IsActive) });
        db.PrinterProfiles.Add(row);
        await ClearOtherDefaultsAsync(row, ct);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.PrinterSaved, row, ct);
        return row.Id;
    }, ct);

    public Task UpdateAsync(Guid id, SavePrinterProfileCommand command, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var row = await db.PrinterProfiles.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound();
        command = await CheckAsync(command, id, ct);
        Apply(row, command);
        (row.UpdatedAt, row.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await ClearOtherDefaultsAsync(row, ct);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.PrinterSaved, row, ct);
    }, ct);

    /// <summary>Removes a printer; templates that named it fall back to the branch's default. The print log keeps its id.</summary>
    public Task DeleteAsync(Guid id, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var row = await db.PrinterProfiles.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound();
        foreach (var t in await db.LabelTemplates.Where(t => t.PrinterProfileId == id).ToListAsync(ct)) t.PrinterProfileId = null;
        db.PrinterProfiles.Remove(row);
        await db.SaveChangesAsync(ct);
        await WriteAuditAsync(AuditActions.PrinterDeleted, row, ct);
    }, ct);

    private async Task<SavePrinterProfileCommand> CheckAsync(SavePrinterProfileCommand c, Guid? id, CancellationToken ct)
    {
        var name = c.Name.Trim();
        if (name.Length is 0 or > 60) throw ProblemException.BadRequest(LabelErrors.PrinterInvalid, "Give the printer a name (up to 60 letters).");
        if (!Enum.IsDefined(c.Kind)) throw ProblemException.BadRequest(LabelErrors.PrinterInvalid, "Choose what paper the printer takes.");
        if (!Dpis.Contains(c.Dpi)) throw ProblemException.BadRequest(LabelErrors.PrinterInvalid, "Resolution is 203, 300 or 600 dpi.");
        if (Math.Abs(c.OffsetXMm) > MaxOffsetMm || Math.Abs(c.OffsetYMm) > MaxOffsetMm)
            throw ProblemException.BadRequest(LabelErrors.PrinterInvalid, $"The offset is at most {MaxOffsetMm} mm each way.");
        if (c.BranchId is { } b && !await db.Branches.AnyAsync(x => x.Id == b, ct))
            throw ProblemException.BadRequest(LabelErrors.PrinterInvalid, "That branch does not exist.");
        if (await db.PrinterProfiles.AnyAsync(p => p.Name == name && p.Id != id, ct))
            throw new ProblemException(409, LabelErrors.PrinterNameTaken, $"A printer named {name} already exists.");
        var dpi = c.Kind == PrinterKind.Sheet ? 600 : c.Dpi;   // an A4 printer is treated as 600
        return c with { Name = name, Dpi = dpi, Remarks = string.IsNullOrWhiteSpace(c.Remarks) ? null : c.Remarks.Trim() };
    }

    private async Task ClearOtherDefaultsAsync(PrinterProfile row, CancellationToken ct)
    {
        if (!row.IsDefault) return;
        foreach (var o in await db.PrinterProfiles.Where(p => p.Id != row.Id && p.BranchId == row.BranchId && p.IsDefault).ToListAsync(ct))
            o.IsDefault = false;
    }

    private static void Apply(PrinterProfile row, SavePrinterProfileCommand c)
    {
        (row.Name, row.BranchId, row.Kind, row.Dpi) = (c.Name, c.BranchId, c.Kind, c.Dpi);
        (row.OffsetXMm, row.OffsetYMm, row.Remarks) = (Math.Round(c.OffsetXMm, 2), Math.Round(c.OffsetYMm, 2), c.Remarks);
        (row.IsDefault, row.IsActive) = (c.IsDefault && c.IsActive, c.IsActive);
    }

    private Task WriteAuditAsync(string action, PrinterProfile row, CancellationToken ct) =>
        audit.WriteAsync(new AuditEntry(action, TenantId, tenant.UserId ?? Guid.Empty, "PrinterProfile", row.Id,
            new { row.Name, Kind = row.Kind.ToString(), row.Dpi, row.OffsetXMm, row.OffsetYMm, row.BranchId, row.IsDefault, row.IsActive }), ct);

    private static PrinterProfileItem ToItem(PrinterProfile p, string? branch) =>
        new(p.Id, p.Name, p.BranchId, branch, p.Kind, p.Dpi, p.OffsetXMm, p.OffsetYMm, p.IsDefault, p.IsActive, p.Remarks);

    private static ProblemException NotFound() => ProblemException.NotFound(LabelErrors.PrinterNotFound, "That printer does not exist.");
}
