using System.Globalization;
using System.Text.RegularExpressions;

namespace EAS.PropertyERP.Modules.Printing.Reports;

/// <summary>What a field holds, which decides how it prints when its format is Auto.</summary>
public enum FieldType { Text = 1, Number = 2, Money = 3, Qty = 4, Date = 5 }

/// <summary>
/// The values a report is drawn with, kept apart from its design: named values (<c>doc.total</c>, <c>company.name</c>) and
/// the lists its sections repeat (<c>items</c>, <c>entries</c>). Values stay typed (decimal, DateOnly, DateTime, string)
/// and are formatted where they print. Template + data = the document.
/// </summary>
public sealed class ReportData
{
    public Dictionary<string, object?> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<Dictionary<string, object?>>> Lists { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? LogoDataUrl { get; set; }

    public ReportData Set(string key, object? value)
    {
        Fields[key] = value is string s && s.Length == 0 ? null : value;
        return this;
    }

    public static Dictionary<string, object?> Row(params (string Key, object? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value is string { Length: 0 } ? null : v.Value, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Turning values into printed text: numbers, money, dates (the software's format or one chosen), words.</summary>
public static partial class ReportFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The software's own date format (as its screens show dates).</summary>
    public const string DefaultDate = "dd-MMM-yyyy";

    /// <summary>The date formats a field can choose (shown with an example in the designer).</summary>
    public static readonly IReadOnlyList<string> DateFormats =
    [
        "dd-MMM-yyyy", "dd-MM-yyyy", "dd/MM/yyyy", "dd.MM.yyyy", "dd MMM yyyy", "dd MMMM yyyy", "MMM dd, yyyy", "MMMM dd, yyyy",
        "yyyy-MM-dd", "dd-MM-yy", "dd/MM/yy", "ddd, dd MMM yyyy", "dddd, dd MMMM yyyy", "MMM yyyy", "MMMM yyyy", "yyyy",
        "dd-MMM-yyyy HH:mm", "dd/MM/yyyy hh:mm tt",
    ];

    public static bool IsNumber(object? v) => v is decimal or int or long or double;

    public static decimal ToDecimal(object? v) => v switch
    {
        decimal d => d,
        int i => i,
        long l => l,
        double x => (decimal)x,
        string s when decimal.TryParse(s, NumberStyles.Number, Inv, out var d) => d,
        _ => 0,
    };

    public static bool IsEmpty(object? v) => v switch
    {
        null => true,
        string s => string.IsNullOrWhiteSpace(s),
        decimal or int or long or double => ToDecimal(v) == 0,
        _ => false,
    };

    /// <summary>A value as it prints with <paramref name="format"/> (Auto = by <paramref name="type"/>).</summary>
    public static string Value(object? value, FieldType type, FieldFormat format, string? dateFormat, int? decimals, bool blankZero)
    {
        if (value is null) return "";
        if (blankZero && IsNumber(value) && ToDecimal(value) == 0) return "";
        var f = format == FieldFormat.Auto
            ? type switch
            {
                FieldType.Money => FieldFormat.Money, FieldType.Qty => FieldFormat.Qty, FieldType.Number => FieldFormat.Number,
                FieldType.Date => FieldFormat.Date, _ => FieldFormat.Text,
            }
            : format;
        switch (f)
        {
            case FieldFormat.Date:
                return value switch
                {
                    DateOnly d => d.ToString(DatePattern(dateFormat), Inv),
                    DateTime t => t.ToString(DatePattern(dateFormat), Inv),
                    DateTimeOffset o => o.ToString(DatePattern(dateFormat), Inv),
                    _ => Text(value),
                };
            case FieldFormat.Money when IsNumber(value):
                return Number(ToDecimal(value), decimals ?? 2, true);
            case FieldFormat.Qty when IsNumber(value):
                return decimals is { } dq ? Number(ToDecimal(value), dq, true) : ToDecimal(value).ToString("#,##0.###", Inv);
            case FieldFormat.Number when IsNumber(value):
                return decimals is { } dn ? Number(ToDecimal(value), dn, false) : ToDecimal(value).ToString("#,##0.##", Inv);
            case FieldFormat.Words when IsNumber(value):
                return PrintFormat.RupeesInWords(ToDecimal(value));
            case FieldFormat.Upper:
                return Text(value).ToUpperInvariant();
            default:
                return Text(value);
        }
    }

    private static string Number(decimal v, int decimals, bool fixedDecimals)
    {
        decimals = Math.Clamp(decimals, 0, 4);
        var pattern = decimals == 0 ? "#,##0" : "#,##0." + new string(fixedDecimals ? '0' : '#', decimals);
        return Math.Round(v, decimals, MidpointRounding.AwayFromZero).ToString(pattern, Inv);
    }

    private static string DatePattern(string? f) => f is not null && DateFormats.Contains(f) ? f : DefaultDate;

    public static string Text(object? value) => value switch
    {
        null => "",
        string s => s,
        decimal d => d.ToString("0.##", Inv),
        DateOnly d => d.ToString(DefaultDate, Inv),
        DateTime t => t.ToString(DefaultDate, Inv),
        IFormattable x => x.ToString(null, Inv),
        _ => value.ToString() ?? "",
    };

    /// <summary>Fills <c>{{key}}</c> (and <c>{{key|money}}</c>…) in typed text from the row, then the document.</summary>
    public static string Fill(string? text, Func<string, (object? Value, FieldType Type)> lookup) =>
        string.IsNullOrEmpty(text) ? "" : Placeholder().Replace(text, m =>
        {
            var (value, type) = lookup(m.Groups[1].Value);
            var filter = m.Groups[2].Success ? m.Groups[2].Value : null;
            var format = filter switch
            {
                "money" => FieldFormat.Money, "number" => FieldFormat.Number, "qty" => FieldFormat.Qty, "upper" => FieldFormat.Upper,
                "words" => FieldFormat.Words, "date" => FieldFormat.Date, _ => FieldFormat.Auto,
            };
            return Value(value, type, format, null, null, false);
        });

    public static IEnumerable<string> Placeholders(string? text) =>
        string.IsNullOrEmpty(text) ? [] : Placeholder().Matches(text).Select(m => m.Groups[1].Value);

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_.]+)\s*(?:\|\s*([a-z]+)\s*)?\}\}")]
    private static partial Regex Placeholder();
}
