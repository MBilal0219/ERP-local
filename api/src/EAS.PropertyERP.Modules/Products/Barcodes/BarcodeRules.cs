using System.Text;
using System.Text.RegularExpressions;
using EAS.PropertyERP.Core.Products;

namespace EAS.PropertyERP.Modules.Products.Barcodes;

public static class BarcodeErrors
{
    public const string NotFound = "barcode_not_found";
    public const string Invalid = "barcode_invalid";
    public const string Taken = "barcode_taken";
    public const string SettingsInvalid = "barcode_settings_invalid";
    public const string LogoInvalid = "company_logo_invalid";
}

/// <summary>What a number rule is filled with for one code.</summary>
public sealed record BarcodeContext(string Sku, string? Category, string? Family, string? Unit, int Year);

/// <summary>
/// The rules every code follows (module 06b §1 and §3): which characters a symbology takes, its check digit, and how a
/// number rule's tokens become a code. Pure functions, shared by generating, typing and the settings preview.
/// </summary>
public static partial class BarcodeRules
{
    public const int MaxLength = 64;
    public static readonly string[] Tokens = ["{PREFIX}", "{SKU}", "{CATEGORY}", "{FAMILY}", "{UNIT}", "{YEAR}", "{SEQ:n}", "{CHECK}"];

    [GeneratedRegex(@"\{(PREFIX|SKU|CATEGORY|FAMILY|UNIT|YEAR|CHECK|SEQ(?::(\d{1,2}))?)\}")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex AnyTokenRegex();

    /// <summary>The GS1 mod-10 check digit of a digit string (EAN, UPC, ITF-14): weights 3 and 1 from the right.</summary>
    public static int Gs1CheckDigit(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[digits.Length - 1 - i] - '0';
            sum += i % 2 == 0 ? d * 3 : d;
        }
        return (10 - sum % 10) % 10;
    }

    private static int DigitsLength(BarcodeSymbology s) => s switch
    {
        BarcodeSymbology.Ean13 => 13,
        BarcodeSymbology.Ean8 => 8,
        BarcodeSymbology.UpcA => 12,
        BarcodeSymbology.Itf14 => 14,
        _ => 0,
    };

    /// <summary>
    /// Checks a typed code against its symbology and returns it as stored: trimmed, and for EAN / UPC / ITF typed without
    /// its check digit, with the check digit added. Null and a reason when it cannot be that symbology.
    /// </summary>
    public static string? Normalize(BarcodeSymbology symbology, string? raw, out string? error)
    {
        error = null;
        var code = raw?.Trim() ?? "";
        if (code.Length == 0) { error = "Enter the code."; return null; }
        if (code.Length > MaxLength) { error = $"A code is at most {MaxLength} characters."; return null; }
        var digits = DigitsLength(symbology);
        if (digits > 0)
        {
            if (!code.All(char.IsAsciiDigit)) { error = $"{Name(symbology)} has digits only."; return null; }
            if (code.Length == digits - 1) return code + Gs1CheckDigit(code);
            if (code.Length != digits) { error = $"{Name(symbology)} has {digits} digits (or {digits - 1} without the check digit)."; return null; }
            if (Gs1CheckDigit(code[..^1]) != code[^1] - '0') { error = $"The last digit of {code} should be {Gs1CheckDigit(code[..^1])} (check digit)."; return null; }
            return code;
        }
        if (symbology == BarcodeSymbology.Code39)
        {
            code = code.ToUpperInvariant();
            if (!code.All(c => char.IsAsciiLetterOrDigit(c) || " -.$/+%".Contains(c))) { error = "Code 39 has letters, digits and - . $ / + % and space only."; return null; }
            return code;
        }
        if (code.Any(c => c < 32 || c > 126)) { error = "Use letters, digits and common signs only (no Urdu or special characters in a code)."; return null; }
        return code;
    }

    public static string Name(BarcodeSymbology s) => s switch
    {
        BarcodeSymbology.Code128 => "Code 128",
        BarcodeSymbology.Ean13 => "EAN-13",
        BarcodeSymbology.Ean8 => "EAN-8",
        BarcodeSymbology.UpcA => "UPC-A",
        BarcodeSymbology.Itf14 => "ITF-14",
        BarcodeSymbology.Gs1_128 => "GS1-128",
        BarcodeSymbology.QrCode => "QR code",
        BarcodeSymbology.DataMatrix => "Data Matrix",
        BarcodeSymbology.Code39 => "Code 39",
        _ => s.ToString(),
    };

    /// <summary>Why a number rule cannot be used, or null: known tokens only, and something that tells codes apart.</summary>
    public static string? PatternProblem(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return "Enter the pattern, e.g. {SKU} or EAS-{SEQ:6}.";
        if (pattern.Length > 100) return "The pattern is at most 100 characters.";
        var unknown = AnyTokenRegex().Matches(pattern).Select(m => m.Value).FirstOrDefault(t => !TokenRegex().IsMatch(t) || TokenRegex().Match(t).Value != t);
        if (unknown is not null) return $"{unknown} is not a token. Use {string.Join(" ", Tokens)}.";
        if (!pattern.Contains("{SKU}") && !Regex.IsMatch(pattern, @"\{SEQ(:\d{1,2})?\}")) return "The pattern needs {SKU} or {SEQ:n}, so every item gets its own code.";
        var literal = AnyTokenRegex().Replace(pattern, "");
        if (literal.Any(c => c < 32 || c > 126)) return "Use letters, digits and common signs only.";
        return null;
    }

    /// <summary>A word as a code part: letters and digits, upper case, at most 6 ("Mora mechanisms" → MORA).</summary>
    public static string Part(string? text) =>
        new string((text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Where(char.IsAsciiLetterOrDigit).Take(6).ToArray() ?? []).ToUpperInvariant();

    /// <summary>
    /// The code a Code 128 rule makes. {SEQ:n} takes <paramref name="seq"/> padded to n digits; {CHECK} is the GS1 check digit
    /// of the digits before it. Empty parts leave no doubled or trailing dashes. A pack code without {UNIT} gets "-{UNIT}".
    /// </summary>
    public static string Expand(string pattern, string? prefix, BarcodeContext c, long seq)
    {
        if (!string.IsNullOrEmpty(c.Unit) && !pattern.Contains("{UNIT}")) pattern += "-{UNIT}";
        var sb = new StringBuilder();
        var last = 0;
        foreach (Match m in TokenRegex().Matches(pattern))
        {
            sb.Append(pattern, last, m.Index - last);
            var name = m.Groups[1].Value;
            sb.Append(name switch
            {
                "PREFIX" => prefix ?? "",
                "SKU" => c.Sku,
                "CATEGORY" => Part(c.Category),
                "FAMILY" => Part(c.Family),
                "UNIT" => Part(c.Unit),
                "YEAR" => c.Year.ToString("0000"),
                "CHECK" => Gs1CheckDigit(new string(sb.ToString().Where(char.IsAsciiDigit).ToArray())).ToString(),
                _ => seq.ToString(new string('0', int.TryParse(m.Groups[2].Value, out var n) ? Math.Clamp(n, 1, 18) : 6)),
            });
            last = m.Index + m.Length;
        }
        sb.Append(pattern, last, pattern.Length - last);
        var code = Regex.Replace(sb.ToString(), "-{2,}", "-").Trim('-', ' ');
        return code.Length > MaxLength ? code[..MaxLength] : code;
    }

    /// <summary>An EAN-13 item number: the GS1 company prefix (or the in-store range 20…) + the item number + check digit.</summary>
    public static string? Ean13(string? gs1Prefix, long seq, out string? error)
    {
        error = null;
        var prefix = string.IsNullOrWhiteSpace(gs1Prefix) ? "20" : gs1Prefix.Trim();
        var room = 12 - prefix.Length;
        var number = seq.ToString();
        if (number.Length > room)
        {
            error = $"The item numbers after {prefix} are used up ({room} digits). Ask GS1 for a longer prefix range.";
            return null;
        }
        var body = prefix + number.PadLeft(room, '0');
        return body + Gs1CheckDigit(body);
    }

    /// <summary>A pattern uses the sequence number.</summary>
    public static bool UsesSeq(string pattern) => Regex.IsMatch(pattern, @"\{SEQ(:\d{1,2})?\}");
}
