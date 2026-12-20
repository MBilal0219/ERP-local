using System.Globalization;
using System.Text;

namespace EAS.PropertyERP.Modules.Printing.Reports;

/// <summary>
/// Barcodes for printed documents, drawn as SVG on the server (so the PDF and the browser print show the same bars):
/// Code 128 (set B, any printable ASCII) and EAN-13 (12 digits + check digit).
/// </summary>
public static class Barcodes
{
    /// <summary>Bar / space widths of the Code 128 symbols 0-106 (106 = stop, 13 modules).</summary>
    public static readonly string[] Code128Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    private static readonly string[] EanL = ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];
    private static readonly string[] EanG = ["0100111", "0110011", "0011011", "0100001", "0011101", "0111001", "0000101", "0010001", "0001001", "0010111"];
    private static readonly string[] EanParity = ["LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"];

    /// <summary>The modules (1 = bar) of a Code 128 B code; characters outside printable ASCII become "?".</summary>
    public static string Code128(string value)
    {
        var codes = new List<int> { 104 };
        foreach (var ch in value) codes.Add(ch is >= ' ' and <= '~' ? ch - 32 : '?' - 32);
        var check = 104;
        for (var i = 1; i < codes.Count; i++) check += codes[i] * i;
        codes.Add(check % 103);
        codes.Add(106);
        var sb = new StringBuilder();
        foreach (var code in codes)
        {
            var bar = true;
            foreach (var w in Code128Patterns[code])
            {
                sb.Append(bar ? '1' : '0', w - '0');
                bar = !bar;
            }
        }
        return sb.ToString();
    }

    /// <summary>The check digit of 12 EAN digits.</summary>
    public static int EanCheck(string twelve)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (twelve[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return (10 - sum % 10) % 10;
    }

    /// <summary>The 13 digits of an EAN-13 (the check digit added or fixed), or null when the value is not 12 / 13 digits.</summary>
    public static string? Ean13Digits(string value)
    {
        var v = value.Trim();
        if (v.Length is not (12 or 13) || !v.All(char.IsAsciiDigit)) return null;
        return v[..12] + EanCheck(v[..12]).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The modules of an EAN-13 (95, guards included).</summary>
    public static string Ean13(string digits)
    {
        var sb = new StringBuilder("101");
        var parity = EanParity[digits[0] - '0'];
        for (var i = 1; i <= 6; i++) sb.Append(parity[i - 1] == 'L' ? EanL[digits[i] - '0'] : EanG[digits[i] - '0']);
        sb.Append("01010");
        for (var i = 7; i <= 12; i++) sb.Append(new string(EanL[digits[i] - '0'].Select(c => c == '0' ? '1' : '0').ToArray()));
        return sb.Append("101").ToString();
    }

    /// <summary>A barcode as an SVG data URL: bars stretched to the box, the value under it when asked.</summary>
    public static string Svg(string value, BarcodeFormat format, bool showText, string fg, string bg)
    {
        var text = value;
        string modules;
        if (format == BarcodeFormat.Ean13 && Ean13Digits(value) is { } digits)
        {
            modules = Ean13(digits);
            text = digits;
        }
        else modules = Code128(value.Length == 0 ? " " : value);
        var quiet = 10;
        var width = modules.Length + quiet * 2;
        const int barHeight = 50;
        var height = showText ? barHeight + 14 : barHeight;
        var sb = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} {height}\" preserveAspectRatio=\"none\">")
            .Append(CultureInfo.InvariantCulture, $"<rect width=\"{width}\" height=\"{height}\" fill=\"{bg}\"/><path fill=\"{fg}\" d=\"");
        for (var i = 0; i < modules.Length;)
        {
            if (modules[i] != '1') { i++; continue; }
            var start = i;
            while (i < modules.Length && modules[i] == '1') i++;
            sb.Append(CultureInfo.InvariantCulture, $"M{start + quiet} 0h{i - start}v{barHeight}h-{i - start}z");
        }
        sb.Append("\"/>");
        if (showText)
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{width / 2}\" y=\"{height - 2}\" font-family=\"Arial, sans-serif\" font-size=\"12\" text-anchor=\"middle\" fill=\"{fg}\">")
                .Append(System.Net.WebUtility.HtmlEncode(text)).Append("</text>");
        sb.Append("</svg>");
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
    }
}
