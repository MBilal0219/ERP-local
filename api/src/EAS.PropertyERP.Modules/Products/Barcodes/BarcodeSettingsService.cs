using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Products;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using EAS.PropertyERP.Modules.Accounts;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Products.Barcodes;

/// <summary>The company's barcode rules as the settings screen shows them; Sample = the next code the rule makes.</summary>
public sealed record BarcodeSettingsItem(
    BarcodeSymbology ItemSymbology, string ItemPattern, string? Prefix, string? Gs1Prefix, long NextSeq, bool AutoOnCreate, bool QrLogo,
    int QrLogoPercent, string? Sample = null, string? SampleError = null);

/// <summary>Barcode settings, General and Number rules (module 06b §3, §4, §10).</summary>
public sealed class BarcodeSettingsService(AppDbContext db, ITenantContext tenant, IAuditLogger audit, IClock clock)
{
    public const int MaxLogoPercent = 20;

    private Guid TenantId => tenant.TenantId ?? throw new TenantContextMissingException();

    public async Task<BarcodeSettingsItem> GetAsync(CancellationToken ct = default) =>
        ToItem(await db.BarcodeSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new BarcodeSettings());

    /// <summary>The company's row, tracked (made on first use) so a generator can take sequence numbers from it.</summary>
    internal async Task<BarcodeSettings> TrackedAsync(CancellationToken ct)
    {
        var s = await db.BarcodeSettings.FirstOrDefaultAsync(ct);
        if (s is not null) return s;
        s = new BarcodeSettings { TenantId = TenantId };
        db.BarcodeSettings.Add(s);
        return s;
    }

    /// <summary>What a rule would make, without saving it: the settings screen's live sample.</summary>
    public BarcodeSettingsItem Preview(BarcodeSettingsItem input)
    {
        var problem = Problem(input);
        return input with { Sample = problem is null ? Sample(input) : null, SampleError = problem };
    }

    public Task<BarcodeSettingsItem> SaveAsync(BarcodeSettingsItem input, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        if (Problem(input) is { } problem) throw ProblemException.BadRequest(BarcodeErrors.SettingsInvalid, problem);
        var s = await TrackedAsync(ct);
        if (input.NextSeq < s.NextSeq && await db.Barcodes.AnyAsync(b => b.Source == BarcodeSource.Generated, ct))
            throw ProblemException.BadRequest(BarcodeErrors.SettingsInvalid,
                $"The next number cannot go back below {s.NextSeq}: codes were already made up to there.");
        (s.ItemSymbology, s.ItemPattern, s.Prefix, s.Gs1Prefix) =
            (input.ItemSymbology, input.ItemPattern.Trim(), Clean(input.Prefix), Clean(input.Gs1Prefix));
        (s.NextSeq, s.AutoOnCreate, s.QrLogo, s.QrLogoPercent) = (input.NextSeq, input.AutoOnCreate, input.QrLogo, input.QrLogoPercent);
        (s.UpdatedAt, s.UpdatedByUserId) = (clock.UtcNow, tenant.UserId);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.BarcodeSettingsChanged, TenantId, tenant.UserId ?? Guid.Empty, "BarcodeSettings", TenantId,
            new { Symbology = s.ItemSymbology.ToString(), s.ItemPattern, s.Prefix, s.Gs1Prefix, s.NextSeq, s.AutoOnCreate, s.QrLogo, s.QrLogoPercent }), ct);
        return ToItem(s);
    }, ct);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? Problem(BarcodeSettingsItem s)
    {
        if (s.ItemSymbology is not (BarcodeSymbology.Code128 or BarcodeSymbology.Ean13)) return "Item codes are Code 128 or EAN-13.";
        if (s.NextSeq is < 1 or > 999_999_999_999) return "The next number is between 1 and 999,999,999,999.";
        if (s.QrLogoPercent is < 5 or > MaxLogoPercent) return $"The logo covers 5% to {MaxLogoPercent}% of a QR code (more would stop it scanning).";
        var prefix = Clean(s.Prefix);
        if (prefix is not null && (prefix.Length > 20 || prefix.Any(c => c < 32 || c > 126))) return "The prefix is at most 20 letters, digits or signs.";
        if (s.ItemSymbology == BarcodeSymbology.Ean13)
        {
            var gs1 = Clean(s.Gs1Prefix);
            if (gs1 is not null && (gs1.Length is < 6 or > 11 || !gs1.All(char.IsAsciiDigit)))
                return "A GS1 company prefix is 6 to 11 digits, as GS1 Pakistan gave it.";
            return BarcodeRules.Ean13(gs1, s.NextSeq, out var error) is null ? error : null;
        }
        return BarcodeRules.PatternProblem(s.ItemPattern);
    }

    private static string Sample(BarcodeSettingsItem s) => s.ItemSymbology == BarcodeSymbology.Ean13
        ? BarcodeRules.Ean13(Clean(s.Gs1Prefix), s.NextSeq, out _)!
        : BarcodeRules.Expand(s.ItemPattern.Trim(), Clean(s.Prefix), new BarcodeContext("MM-H-050", "Mora mechanisms", "Mora mechanism heavy", null, DateTime.UtcNow.Year), s.NextSeq);

    private static BarcodeSettingsItem ToItem(BarcodeSettings s)
    {
        var item = new BarcodeSettingsItem(s.ItemSymbology, s.ItemPattern, s.Prefix, s.Gs1Prefix, s.NextSeq, s.AutoOnCreate, s.QrLogo, s.QrLogoPercent);
        return item with { Sample = Problem(item) is null ? Sample(item) : null };
    }
}
