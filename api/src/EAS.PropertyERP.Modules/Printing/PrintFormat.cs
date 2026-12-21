using System.Globalization;
using System.Net;

namespace EAS.PropertyERP.Modules.Printing;

/// <summary>Numbers, dates and escaping as the ERP's screens show them (money: 1,250.00; dates: 18-Dec-2026, Pakistan time).</summary>
public static class PrintFormat
{
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly TimeZoneInfo Pakistan = FindZone();

    /// <summary>HTML-escaped text; null = empty.</summary>
    public static string H(string? text) => text is null ? "" : WebUtility.HtmlEncode(text);

    /// <summary>Escaped, with line breaks kept.</summary>
    public static string Lines(string? text) => H(text?.Trim()).Replace("\r\n", "\n").Replace("\n", "<br>");

    public static string Money(decimal value) => (value < 0 ? "-" : "") + Math.Abs(value).ToString("#,##0.00", CultureInfo.InvariantCulture);

    /// <summary>Blank for zero (table cells).</summary>
    public static string Amount(decimal value) => value == 0 ? "" : Money(value);

    public static string Qty(decimal value) => value.ToString("#,##0.###", CultureInfo.InvariantCulture);

    public static string Date(DateOnly d) => $"{d.Day:00}-{Months[d.Month - 1]}-{d.Year}";

    /// <summary>The moment in Pakistan time.</summary>
    public static DateTime Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Pakistan).DateTime;

    public static string Date(DateTimeOffset at, bool withTime = false)
    {
        var local = TimeZoneInfo.ConvertTime(at, Pakistan);
        var day = Date(DateOnly.FromDateTime(local.DateTime));
        return withTime ? $"{day} {local:HH:mm}" : day;
    }

    /// <summary>"Rupees four thousand eight hundred and fifty only" (paisas when there are any).</summary>
    public static string RupeesInWords(decimal amount)
    {
        amount = Math.Round(Math.Abs(amount), 2);
        var rupees = (long)Math.Floor(amount);
        var paisa = (int)((amount - rupees) * 100);
        var words = $"Rupees {Words(rupees)}";
        if (paisa > 0) words += $" and {Words(paisa)} paisa";
        return words + " only";
    }

    private static readonly string[] Small =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen",
            "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>English words in the Pakistani system (thousand, lakh, crore).</summary>
    public static string Words(long n)
    {
        if (n < 20) return Small[n];
        if (n < 100) return Tens[n / 10] + (n % 10 > 0 ? "-" + Small[n % 10] : "");
        if (n < 1000) return Small[n / 100] + " hundred" + (n % 100 > 0 ? " " + Words(n % 100) : "");
        foreach (var (size, name) in new[] { (10_000_000L, "crore"), (100_000L, "lakh"), (1_000L, "thousand") })
            if (n >= size) return Words(n / size) + " " + name + (n % size > 0 ? " " + Words(n % size) : "");
        return n.ToString(CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi"); }
        catch (Exception) { return TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "Pakistan", "Pakistan"); }
    }
}
