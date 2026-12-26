using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Company.FormDesign;

public sealed record FormFieldItem(string FieldKey, string? Caption, bool IsVisible, bool IsRequired, bool IsReadOnly, int? SortOrder);

/// <summary>The Form Designer's settings of one form: read by its screen, saved whole by the designer.</summary>
public sealed partial class FormDesignService(AppDbContext db, ITenantContext tenant, IAuditLogger audit)
{
    public const string Invalid = "form_design_invalid";
    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    [GeneratedRegex("^[a-z][a-zA-Z0-9.]{1,59}$")]
    private static partial Regex KeyRule();

    public async Task<IReadOnlyList<FormFieldItem>> GetAsync(string formKey, CancellationToken ct = default)
    {
        CheckKey(formKey);
        return await db.FormFieldSettings.AsNoTracking().Where(f => f.FormKey == formKey).OrderBy(f => f.FieldKey)
            .Select(f => new FormFieldItem(f.FieldKey, f.Caption, f.IsVisible, f.IsRequired, f.IsReadOnly, f.SortOrder)).ToListAsync(ct);
    }

    /// <summary>Replaces the form's settings. A field left at its built state needs no row, so it is not stored.</summary>
    public Task<IReadOnlyList<FormFieldItem>> SaveAsync(string formKey, IReadOnlyList<FormFieldItem> fields, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        CheckKey(formKey);
        if (fields.Count > 200) throw ProblemException.BadRequest(Invalid, "A form has at most 200 fields.");
        if (fields.GroupBy(f => f.FieldKey).Any(g => g.Count() > 1)) throw ProblemException.BadRequest(Invalid, "Each field once.");
        var rows = new List<FormFieldSetting>();
        foreach (var f in fields)
        {
            CheckKey(f.FieldKey);
            var caption = string.IsNullOrWhiteSpace(f.Caption) ? null : f.Caption.Trim();
            if (caption?.Length > 60) throw ProblemException.BadRequest(Invalid, "A caption is at most 60 characters.");
            if (f.IsRequired && !f.IsVisible) throw ProblemException.BadRequest(Invalid, $"{caption ?? f.FieldKey}: a required field must show.");
            if (f.SortOrder is < 0 or > 999) throw ProblemException.BadRequest(Invalid, "The order is 0 to 999.");
            if (caption is null && f.IsVisible && !f.IsRequired && !f.IsReadOnly && f.SortOrder is null) continue;
            rows.Add(new FormFieldSetting
            {
                TenantId = TenantId, FormKey = formKey, FieldKey = f.FieldKey, Caption = caption, IsVisible = f.IsVisible,
                IsRequired = f.IsRequired, IsReadOnly = f.IsReadOnly, SortOrder = f.SortOrder,
            });
        }
        await db.FormFieldSettings.Where(f => f.FormKey == formKey).ExecuteDeleteAsync(ct);
        db.FormFieldSettings.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.FormDesignChanged, TenantId, tenant.UserId ?? Guid.Empty, "FormDesign", TenantId,
            new { formKey, fields = rows.Select(r => new { r.FieldKey, r.Caption, r.IsVisible, r.IsRequired, r.IsReadOnly, r.SortOrder }) }), ct);
        return await GetAsync(formKey, ct);
    }, ct);

    /// <summary>The required fields of a form and their labels, for the server's own check.</summary>
    public async Task<IReadOnlyDictionary<string, string?>> RequiredAsync(string formKey, CancellationToken ct = default) =>
        await db.FormFieldSettings.AsNoTracking().Where(f => f.FormKey == formKey && f.IsRequired).ToDictionaryAsync(f => f.FieldKey, f => f.Caption, ct);

    /// <summary>The fields locked after save and their labels: an existing record keeps their values.</summary>
    public async Task<IReadOnlyDictionary<string, string?>> LockedAsync(string formKey, CancellationToken ct = default) =>
        await db.FormFieldSettings.AsNoTracking().Where(f => f.FormKey == formKey && f.IsReadOnly).ToDictionaryAsync(f => f.FieldKey, f => f.Caption, ct);

    private static void CheckKey(string key)
    {
        if (string.IsNullOrEmpty(key) || !KeyRule().IsMatch(key)) throw ProblemException.BadRequest(Invalid, "Unknown form or field.");
    }
}
