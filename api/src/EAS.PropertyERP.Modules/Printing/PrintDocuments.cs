using System.Text;
using EAS.PropertyERP.Core.Accounts;
using static EAS.PropertyERP.Modules.Printing.PrintFormat;

namespace EAS.PropertyERP.Modules.Printing;

public sealed record VoucherPrintLine(string AccountCode, string AccountName, string? Narration, decimal Debit, decimal Credit, decimal? Balance);

/// <summary>A voucher as printed (eas-accounts' day book voucher print). <paramref name="Balances"/>: Account Control's "print balance" is on.</summary>
public sealed record VoucherPrintModel(
    string VoucherNo, string VoucherType, DateOnly Date, string? Narration, string? Reference, decimal Amount, string? Stamp, string? CreatedBy,
    bool Balances, IReadOnlyList<VoucherPrintLine> Lines);

public sealed record InvoicePrintLine(
    string Sku, string Name, string? NameUr, string? Variant, decimal Qty, string Unit, decimal Rate, decimal Discount, decimal Amount);

/// <summary>A sales invoice as printed. <paramref name="PreviousBalance"/>: credit customers only (their balance before this invoice).</summary>
public sealed record InvoicePrintModel(
    string Number, DateOnly Date, DateOnly? DueDate, string CustomerName, string? CustomerNameUr, string? CustomerPhone, string? CustomerAddress,
    bool WalkIn, string? CustomerRef, string? BiltyNo, string? VehicleNo, string BranchName, string StoreName, IReadOnlyList<InvoicePrintLine> Lines,
    decimal Subtotal, decimal Discount, decimal Freight, decimal Total, decimal Received, decimal? PreviousBalance, string? Notes, string? Stamp);

/// <summary>The bodies of the documents the engine prints. Each draws an A4 / A5 layout and a compact thermal one.</summary>
public static class PrintDocuments
{
    private static readonly Dictionary<string, string> VoucherLabels = new()
    {
        [VoucherTypes.CashReceipt] = "Cash receipt voucher", [VoucherTypes.CashPayment] = "Cash payment voucher",
        [VoucherTypes.BankReceipt] = "Bank receipt voucher", [VoucherTypes.BankPayment] = "Bank payment voucher",
        [VoucherTypes.Contra] = "Cash / bank transfer voucher", [VoucherTypes.Journal] = "Journal voucher",
        [VoucherTypes.Opening] = "Opening balances voucher", [VoucherTypes.ChequeReceived] = "Cheque received voucher",
        [VoucherTypes.ChequeIssued] = "Cheque issued voucher", [VoucherTypes.Stock] = "Stock voucher",
        [VoucherTypes.Purchase] = "Purchase voucher", [VoucherTypes.Sale] = "Sales voucher",
    };

    public static string VoucherTitle(string type) => VoucherLabels.GetValueOrDefault(type, $"{type} voucher");

    public static string Voucher(VoucherPrintModel v, PrintOptions o)
    {
        var sb = new StringBuilder();
        sb.Append("<div class=\"facts\">")
            .Append(Fact("Date", Date(v.Date))).Append(Fact("Type", VoucherTitle(v.VoucherType).Replace(" voucher", "")))
            .Append(Fact("Amount", Money(v.Amount))).Append(Fact("Reference", v.Reference ?? "—")).Append("</div>");
        sb.Append("<div class=\"note\"><span>Narration</span>").Append(v.Narration is { Length: > 0 } ? Lines(v.Narration) : "&nbsp;").Append("</div>");
        if (o.Thermal)
        {
            sb.Append("<table class=\"lines\"><thead><tr><th>Account</th><th class=\"num\">Dr / Cr</th></tr></thead><tbody>");
            foreach (var l in v.Lines)
                sb.Append("<tr class=\"item\"><td>").Append(H(l.AccountName)).Append("<span class=\"sub\">").Append(H(l.AccountCode))
                    .Append(l.Narration is { Length: > 0 } ? " · " + H(l.Narration) : "").Append("</span></td><td class=\"num\">")
                    .Append(l.Debit != 0 ? Money(l.Debit) + " Dr" : Money(l.Credit) + " Cr").Append("</td></tr>");
            sb.Append("</tbody><tfoot><tr><td>Total</td><td class=\"num\">").Append(Money(v.Amount)).Append("</td></tr></tfoot></table>");
        }
        else
        {
            sb.Append("<table class=\"lines\"><thead><tr><th class=\"sno\">#</th><th>Account</th><th>Narration</th><th class=\"num\">Debit</th><th class=\"num\">Credit</th>")
                .Append(v.Balances ? "<th class=\"num\">Balance</th>" : "").Append("</tr></thead><tbody>");
            var i = 0;
            foreach (var l in v.Lines)
                sb.Append("<tr><td class=\"sno\">").Append(++i).Append("</td><td>").Append(H(l.AccountName)).Append("<span class=\"sub\">")
                    .Append(H(l.AccountCode)).Append("</span></td><td>").Append(H(l.Narration)).Append("</td><td class=\"num\">").Append(Amount(l.Debit))
                    .Append("</td><td class=\"num\">").Append(Amount(l.Credit)).Append("</td>")
                    .Append(v.Balances ? $"<td class=\"num\">{Side(l.Balance)}</td>" : "").Append("</tr>");
            sb.Append("</tbody><tfoot><tr><td colspan=\"3\" class=\"num\">Totals</td><td class=\"num\">").Append(Money(v.Amount))
                .Append("</td><td class=\"num\">").Append(Money(v.Amount)).Append("</td>").Append(v.Balances ? "<td></td>" : "").Append("</tr></tfoot></table>");
        }
        if (o.Doc.AmountInWords) sb.Append("<p class=\"words\">").Append(H(RupeesInWords(v.Amount))).Append("</p>");
        if (v.CreatedBy is { Length: > 0 }) sb.Append("<div class=\"lh-line\">Entered by ").Append(H(v.CreatedBy)).Append("</div>");
        return sb.ToString();
    }

    public static string Invoice(InvoicePrintModel s, PrintOptions o)
    {
        var sb = new StringBuilder();
        sb.Append("<div class=\"facts\">").Append(Fact("Date", Date(s.Date)));
        sb.Append(s.DueDate is { } due ? Fact("Due date", Date(due)) : Fact("Payment", s.WalkIn ? "Cash" : "Credit"));
        sb.Append(Fact("Store", s.StoreName));
        sb.Append(s.CustomerRef is { Length: > 0 } ? Fact("Your ref", s.CustomerRef) : Fact("Branch", s.BranchName));
        if (s.BiltyNo is { Length: > 0 }) sb.Append(Fact("Bilty no", s.BiltyNo));
        if (s.VehicleNo is { Length: > 0 }) sb.Append(Fact("Vehicle", s.VehicleNo));
        sb.Append("</div>");

        sb.Append("<div class=\"parties\"><div class=\"box\"><span>Bill to</span><b>").Append(H(s.CustomerName)).Append("</b>");
        if (o.ShowUrdu && s.CustomerNameUr is { Length: > 0 }) sb.Append("<div class=\"ur\" lang=\"ur\">").Append(H(s.CustomerNameUr)).Append("</div>");
        var contact = string.Join(" · ", new[] { s.CustomerAddress, s.CustomerPhone }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(H));
        if (contact.Length > 0) sb.Append("<div class=\"sub\">").Append(contact).Append("</div>");
        sb.Append("</div></div>");

        var hasDiscount = s.Lines.Any(l => l.Discount != 0);
        if (o.Thermal)
        {
            sb.Append("<table class=\"lines\"><thead><tr><th>Item</th><th class=\"num\">Amount</th></tr></thead><tbody>");
            foreach (var l in s.Lines)
            {
                sb.Append("<tr class=\"item\"><td colspan=\"2\"><b>").Append(H(l.Name)).Append("</b>").Append(Urdu(l.NameUr, o))
                    .Append(l.Variant is { Length: > 0 } ? $"<span class=\"sub\">{H(l.Variant)}</span>" : "").Append("</td></tr>");
                sb.Append("<tr><td class=\"sub\">").Append(Qty(l.Qty)).Append(' ').Append(H(l.Unit)).Append(" × ").Append(Money(l.Rate))
                    .Append(l.Discount != 0 ? $" − {Money(l.Discount)}" : "").Append("</td><td class=\"num\">").Append(Money(l.Amount)).Append("</td></tr>");
            }
            sb.Append("</tbody></table>");
        }
        else
        {
            sb.Append("<table class=\"lines\"><thead><tr><th class=\"sno\">#</th><th>Item</th><th class=\"num\">Qty</th><th class=\"num\">Rate</th>")
                .Append(hasDiscount ? "<th class=\"num\">Discount</th>" : "").Append("<th class=\"num\">Amount</th></tr></thead><tbody>");
            var i = 0;
            foreach (var l in s.Lines)
                sb.Append("<tr><td class=\"sno\">").Append(++i).Append("</td><td>").Append(H(l.Name)).Append(Urdu(l.NameUr, o))
                    .Append(Sub(o.Doc.ShowSku ? l.Sku : null, l.Variant)).Append("</td><td class=\"num\">")
                    .Append(Qty(l.Qty)).Append(' ').Append(H(l.Unit)).Append("</td><td class=\"num\">").Append(Money(l.Rate)).Append("</td>")
                    .Append(hasDiscount ? $"<td class=\"num\">{Amount(l.Discount)}</td>" : "").Append("<td class=\"num\">").Append(Money(l.Amount)).Append("</td></tr>");
            sb.Append("</tbody></table>");
        }

        var balanceDue = s.Total - s.Received;
        sb.Append("<div class=\"after\"><div>");
        if (s.Notes is { Length: > 0 }) sb.Append("<div class=\"note\"><span>Notes</span>").Append(Lines(s.Notes)).Append("</div>");
        if (o.Doc.AmountInWords) sb.Append("<p class=\"words\">").Append(H(RupeesInWords(s.Total))).Append("</p>");
        sb.Append("</div><table class=\"totals\">")
            .Append(Row("Subtotal", s.Subtotal));
        if (s.Discount != 0) sb.Append(Row("Discount", -s.Discount));
        if (s.Freight != 0) sb.Append(Row("Freight", s.Freight));
        sb.Append(Row("Total", s.Total, "grand"));
        if (s.Received != 0) sb.Append(Row("Received", s.Received)).Append(Row("Balance", balanceDue));
        if (o.Doc.PreviousBalance && s.PreviousBalance is { } prev)
            sb.Append(Row("Previous balance", prev)).Append(Row("Total due", prev + balanceDue, "grand"));
        sb.Append("</table></div>");
        return sb.ToString();
    }

    private static string Sub(string? sku, string? variant)
    {
        var text = string.Join(" · ", new[] { sku, variant }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => H(x)));
        return text.Length == 0 ? "" : $"<span class=\"sub\">{text}</span>";
    }

    private static string Fact(string label, string value) => $"<div><span>{H(label)}</span><b>{H(value)}</b></div>";

    private static string Row(string label, decimal value, string? css = null) =>
        $"<tr{(css is null ? "" : $" class=\"{css}\"")}><td>{H(label)}</td><td class=\"num\">{Money(value)}</td></tr>";

    private static string Urdu(string? text, PrintOptions o) => o.ShowUrdu && text is { Length: > 0 } ? $"<span class=\"ur\" lang=\"ur\">{H(text)}</span>" : "";

    private static string Side(decimal? balance) => balance is null or 0 ? "—" : $"{Money(Math.Abs(balance.Value))} {(balance > 0 ? "Dr" : "Cr")}";
}
