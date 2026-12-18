using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Purchasing;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Labels;

/// <summary>
/// Printing labels (module 06b step 3 §7), server side: the lines a print button starts with, the label data of many
/// lines at once, and the print log. The browser draws and prints the labels (exact @page sizes, codes as SVG).
/// </summary>
public sealed class LabelPrintService(AppDbContext db, ITenantContext tenant, LabelDataService data, IAuditLogger audit, IClock clock)
{
    public const int MaxRows = 300;
    public const int MaxCopiesPerRow = 1000;
    public const int MaxLabels = 10_000;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    /// <summary>
    /// What a print button prints. Product: each of its items once. Purchase / stock document: one label per pack on each
    /// line (5 dozen → 5 labels), with the line's batch. Batch: one label of that batch.
    /// </summary>
    public async Task<PrintRows> RowsAsync(string source, Guid id, CancellationToken ct = default)
    {
        switch (source)
        {
            case PrintSources.Product:
            {
                var name = await db.Products.AsNoTracking().Where(p => p.Id == id).Select(p => p.Name).FirstOrDefaultAsync(ct) ?? throw NotFound("product");
                var variants = await db.ProductVariants.AsNoTracking().Where(v => v.ProductId == id && v.IsActive)
                    .OrderBy(v => v.IsDefault).ThenBy(v => v.Sku).Select(v => new { v.Id, v.IsDefault }).ToListAsync(ct);
                // a product with colours / sizes prints those, not its hidden default
                if (variants.Count > 1) variants = variants.Where(v => !v.IsDefault).ToList();
                return new PrintRows(source, id, name, variants.Select(v => new PrintRow(v.Id, null, null, 1)).ToList());
            }
            case PrintSources.Purchase:
            {
                var head = await db.Purchases.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.PurchaseNo, p.Status }).FirstOrDefaultAsync(ct)
                           ?? throw NotFound("purchase");
                var lines = await db.PurchaseLines.AsNoTracking().Where(l => l.PurchaseId == id)
                    .Select(l => new { l.VariantId, l.ProductUnitId, l.BatchId, l.Qty }).ToListAsync(ct);
                var label = head.PurchaseNo ?? (head.Status == PurchaseStatus.Draft ? "Draft purchase" : "Purchase");
                return new PrintRows(source, id, label, lines.Select(l => new PrintRow(l.VariantId, l.ProductUnitId, l.BatchId, Copies(l.Qty))).ToList());
            }
            case PrintSources.Stock:
            {
                var docNo = await db.StockDocuments.AsNoTracking().Where(d => d.Id == id).Select(d => d.DocNo).FirstOrDefaultAsync(ct) ?? throw NotFound("stock document");
                var lines = await db.StockDocumentLines.AsNoTracking().Where(l => l.DocumentId == id)
                    .Select(l => new { l.VariantId, l.ProductUnitId, l.BatchId, l.Qty }).ToListAsync(ct);
                return new PrintRows(source, id, docNo, lines.Where(l => l.Qty > 0).Select(l => new PrintRow(l.VariantId, l.ProductUnitId, l.BatchId, Copies(l.Qty))).ToList());
            }
            case PrintSources.Batch:
            {
                var batch = await db.StockBatches.AsNoTracking().Where(b => b.Id == id).Select(b => new { b.VariantId, b.BatchNo }).FirstOrDefaultAsync(ct)
                            ?? throw NotFound("batch");
                return new PrintRows(source, id, batch.BatchNo, [new PrintRow(batch.VariantId, null, id, 1)]);
            }
            default:
                throw ProblemException.BadRequest(LabelErrors.PrintInvalid, "Labels can be printed from a product, purchase, stock document or batch.");
        }
    }

    /// <summary>The label data of each line, in order (the same item, pack and batch is read once).</summary>
    public async Task<IReadOnlyList<LabelData>> DataAsync(IReadOnlyList<PrintRow> rows, CancellationToken ct = default)
    {
        if (rows.Count is 0 or > MaxRows)
            throw ProblemException.BadRequest(LabelErrors.PrintInvalid, $"Print 1 to {MaxRows} lines at a time.");
        var cache = new Dictionary<(Guid, Guid?, Guid?), LabelData>();
        var result = new List<LabelData>(rows.Count);
        foreach (var r in rows)
        {
            var key = (r.VariantId, r.ProductUnitId, r.BatchId);
            if (!cache.TryGetValue(key, out var label))
            {
                label = await data.ForVariantAsync(r.VariantId, r.ProductUnitId, ct, r.BatchId)
                        ?? throw ProblemException.NotFound(LabelErrors.PrintInvalid, "An item on this print no longer exists.");
                cache[key] = label;
            }
            result.Add(label);
        }
        return result;
    }

    /// <summary>Writes the print log (and the audit) after the browser printed.</summary>
    public async Task<Guid> LogAsync(LogPrintCommand c, CancellationToken ct = default)
    {
        if (!PrintSources.All.Contains(c.Source)) throw ProblemException.BadRequest(LabelErrors.PrintInvalid, "Unknown print source.");
        if (c.Labels is < 1 or > MaxLabels || c.Items < 1 || c.Items > c.Labels)
            throw ProblemException.BadRequest(LabelErrors.PrintInvalid, $"Print 1 to {MaxLabels:N0} labels at a time.");
        var template = await db.LabelTemplates.AsNoTracking().Where(t => t.Id == c.TemplateId).Select(t => t.Name).FirstOrDefaultAsync(ct)
                       ?? throw ProblemException.NotFound(LabelErrors.TemplateNotFound, "This label template does not exist.");
        if (c.PrinterProfileId is { } p && !await db.PrinterProfiles.AnyAsync(x => x.Id == p, ct))
            throw ProblemException.NotFound(LabelErrors.PrinterNotFound, "That printer does not exist.");
        var summary = string.IsNullOrWhiteSpace(c.Summary) ? null : c.Summary.Trim();
        if (summary is { Length: > 400 }) summary = summary[..399] + "…";
        var row = new LabelPrintLog
        {
            Id = Guid.CreateVersion7(), TenantId = TenantId, TemplateId = c.TemplateId, PrinterProfileId = c.PrinterProfileId, Source = c.Source,
            SourceId = c.SourceId, Labels = c.Labels, Items = c.Items, Summary = summary, CreatedAt = clock.UtcNow, CreatedByUserId = tenant.UserId ?? Guid.Empty,
        };
        db.LabelPrintLogs.Add(row);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.LabelsPrinted, TenantId, tenant.UserId ?? Guid.Empty, "LabelPrintLog", row.Id,
            new { Name = $"{c.Labels} × {template}", Template = template, c.Labels, c.Items, c.Source, Summary = summary }), ct);
        return row.Id;
    }

    /// <summary>The latest prints, newest first (optionally of one source record, e.g. a batch).</summary>
    public async Task<IReadOnlyList<PrintLogItem>> LogListAsync(Guid? sourceId, int take, CancellationToken ct = default)
    {
        var query = db.LabelPrintLogs.AsNoTracking();
        if (sourceId is { } s) query = query.Where(l => l.SourceId == s);
        var rows = await query.OrderByDescending(l => l.CreatedAt).Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
        var templateIds = rows.Select(r => r.TemplateId).Distinct().ToList();
        var printerIds = rows.Where(r => r.PrinterProfileId != null).Select(r => r.PrinterProfileId!.Value).Distinct().ToList();
        var userIds = rows.Select(r => r.CreatedByUserId).Distinct().ToList();
        var templates = await db.LabelTemplates.AsNoTracking().Where(t => templateIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var printers = await db.PrinterProfiles.AsNoTracking().Where(p => printerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(r => new PrintLogItem(r.Id, r.TemplateId, templates.GetValueOrDefault(r.TemplateId) ?? "(removed)", r.PrinterProfileId,
            r.PrinterProfileId is { } p ? printers.GetValueOrDefault(p) : null, r.Source, r.SourceId, r.Labels, r.Items, r.Summary, r.CreatedAt,
            users.GetValueOrDefault(r.CreatedByUserId))).ToList();
    }

    /// <summary>One label per pack: 5 dozen → 5; a part pack still gets one; never more than the per-line cap.</summary>
    private static int Copies(decimal qty) => (int)Math.Clamp(Math.Ceiling(qty), 1, MaxCopiesPerRow);

    private static ProblemException NotFound(string what) => ProblemException.NotFound(LabelErrors.PrintInvalid, $"That {what} does not exist.");
}
