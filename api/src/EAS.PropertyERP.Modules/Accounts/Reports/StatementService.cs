using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Core.Company;
using EAS.PropertyERP.Core.Tenancy;
using EAS.PropertyERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Reports;

public sealed record TrialBalanceRow(
    Guid Id, Guid? ParentId, int Level, string Code, string Name, AccountNature Nature, bool IsPostable,
    decimal Opening, decimal Debit, decimal Credit, decimal Closing);

/// <summary>Totals are over accounts (leaves) only, split by side.</summary>
public sealed record TrialBalance(
    DateOnly From, DateOnly To, IReadOnlyList<TrialBalanceRow> Rows, decimal OpeningDebit, decimal OpeningCredit,
    decimal Debit, decimal Credit, decimal ClosingDebit, decimal ClosingCredit, bool IsBalanced);

/// <summary>Amount is positive in the section's natural direction.</summary>
public sealed record StatementRow(Guid Id, Guid? ParentId, int Level, string Code, string Name, bool IsPostable, decimal Amount);

public sealed record ProfitAndLoss(
    DateOnly From, DateOnly To, IReadOnlyList<StatementRow> Income, IReadOnlyList<StatementRow> CostOfSales, IReadOnlyList<StatementRow> Expenses,
    decimal TotalIncome, decimal TotalCostOfSales, decimal GrossProfit, decimal TotalExpenses, decimal NetProfit);

public sealed record BalanceSheet(
    DateOnly AsOf, IReadOnlyList<StatementRow> Assets, IReadOnlyList<StatementRow> Liabilities, IReadOnlyList<StatementRow> Equity,
    decimal RetainedEarnings, decimal CurrentProfit, decimal TotalAssets, decimal TotalLiabilities, decimal TotalEquity, bool IsBalanced);

public sealed record AccountsSummary(
    decimal Cash, decimal Bank, decimal ChequesInHand, decimal Receivable, decimal Payable, DateOnly MonthStart,
    decimal MonthIncome, decimal MonthExpense, decimal MonthProfit, int TodayVouchers);

/// <summary>Income and costs (cost of sales + expenses) of one calendar month.</summary>
public sealed record DashboardMonth(DateOnly Month, decimal Income, decimal Expense);

/// <summary>Balance is positive: what the party owes (receivables) or is owed (payables).</summary>
public sealed record DashboardParty(Guid Id, string Code, string Name, PartyType Type, decimal Balance, decimal? CreditLimit);

/// <summary>
/// The owner's dashboard: the summary, last month to the same day (the baseline), the last six months,
/// and the parties with the biggest balances on each side.
/// </summary>
public sealed record AccountsDashboard(
    AccountsSummary Summary, DateOnly PreviousFrom, DateOnly PreviousTo, decimal PreviousIncome, decimal PreviousExpense,
    IReadOnlyList<DashboardMonth> Months, int ReceivableParties, int PayableParties, int OverCreditLimit,
    IReadOnlyList<DashboardParty> TopReceivables, IReadOnlyList<DashboardParty> TopPayables);

/// <summary>Trial balance, profit and loss, balance sheet and the dashboard figures — one tree, one set of lines.</summary>
public sealed class StatementService(AppDbContext db, IBranchScope branches, BalanceReader balances, IClock clock)
{
    private const string CostOfSalesKey = "COST_OF_SALES";
    private static readonly AccountType[] PartyTypes =
        [AccountType.Customer, AccountType.Vendor, AccountType.ScrapBuyer, AccountType.Contractor, AccountType.OtherParty, AccountType.EmployeePayable, AccountType.EmployeeAdvance];

    public async Task<TrialBalance> TrialBalanceAsync(DateOnly from, DateOnly to, bool includeZero, CancellationToken ct = default)
    {
        var nodes = await NodesAsync(ct);
        var own = await balances.MovementAsync(from, to, (await branches.GetAsync(ct)).VisibleIds, ct);
        var totals = BalanceReader.RollUp(nodes, own, (a, b) => a + b);
        var rows = nodes.Select(n =>
            {
                var m = totals.GetValueOrDefault(n.Id);
                return new TrialBalanceRow(n.Id, n.ParentId, n.Level, n.Code, n.Name, n.Nature, n.IsPostable, m.Opening, m.Debit, m.Credit, m.Closing);
            })
            .Where(r => includeZero || r.Opening != 0 || r.Debit != 0 || r.Credit != 0)
            .ToList();
        var leaves = own.Values.ToList();
        var (openingDr, openingCr) = Sides(leaves.Select(m => m.Opening));
        var (closingDr, closingCr) = Sides(leaves.Select(m => m.Closing));
        var (debit, credit) = (leaves.Sum(m => m.Debit), leaves.Sum(m => m.Credit));
        return new TrialBalance(from, to, rows, openingDr, openingCr, debit, credit, closingDr, closingCr,
            debit == credit && openingDr == openingCr && closingDr == closingCr);
    }

    public async Task<ProfitAndLoss> ProfitAndLossAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var nodes = await NodesAsync(ct);
        var own = (await balances.MovementAsync(from, to, (await branches.GetAsync(ct)).VisibleIds, ct))
            .ToDictionary(m => m.Key, m => m.Value.Debit - m.Value.Credit);
        var totals = BalanceReader.RollUp(nodes, own);
        var costRoot = nodes.FirstOrDefault(n => n.SystemKey == CostOfSalesKey);
        bool IsCost(AccountNode n) => costRoot is not null && (n.Id == costRoot.Id || n.Code.StartsWith(costRoot.Code + "-", StringComparison.Ordinal));

        var income = Rows(nodes.Where(n => n.Nature == AccountNature.Income), totals, -1);
        var cost = Rows(nodes.Where(n => n.Nature == AccountNature.Expense && IsCost(n)), totals, 1);
        // The "Expenses" root would count cost of sales twice: show its groups only.
        var expenses = Rows(nodes.Where(n => n.Nature == AccountNature.Expense && n.Level > 1 && !IsCost(n)), totals, 1);
        var (totalIncome, totalCost, totalExpenses) = (Leaves(income), Leaves(cost), Leaves(expenses));
        return new ProfitAndLoss(from, to, income, cost, expenses, totalIncome, totalCost, totalIncome - totalCost, totalExpenses, totalIncome - totalCost - totalExpenses);
    }

    public async Task<BalanceSheet> BalanceSheetAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var nodes = await NodesAsync(ct);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var own = await balances.ClosingAsync(asOf, visible, ct);
        var totals = BalanceReader.RollUp(nodes, own);
        var assets = Rows(nodes.Where(n => n.Nature == AccountNature.Asset), totals, 1);
        var liabilities = Rows(nodes.Where(n => n.Nature == AccountNature.Liability), totals, -1);
        var equity = Rows(nodes.Where(n => n.Nature == AccountNature.Equity), totals, -1);

        // Profit is not posted to equity: this year's is shown separately from everything earned before it.
        var yearStart = await db.FiscalYears.Where(y => y.StartDate <= asOf && y.EndDate >= asOf).Select(y => (DateOnly?)y.StartDate).FirstOrDefaultAsync(ct) ?? asOf;
        var result = nodes.Where(n => n.IsPostable && n.Nature is AccountNature.Income or AccountNature.Expense).Select(n => n.Id).ToHashSet();
        var allProfit = -own.Where(b => result.Contains(b.Key)).Sum(b => b.Value);
        var before = await balances.ClosingAsync(yearStart.AddDays(-1), visible, ct);
        var retained = -before.Where(b => result.Contains(b.Key)).Sum(b => b.Value);

        var (totalAssets, totalLiabilities) = (Leaves(assets), Leaves(liabilities));
        var totalEquity = Leaves(equity) + allProfit;
        return new BalanceSheet(asOf, assets, liabilities, equity, retained, allProfit - retained, totalAssets, totalLiabilities, totalEquity,
            totalAssets == totalLiabilities + totalEquity);
    }

    public async Task<AccountsSummary> SummaryAsync(CancellationToken ct = default)
    {
        var today = BusinessDate.Of(clock.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var leaves = (await NodesAsync(ct)).Where(n => n.IsPostable).ToDictionary(n => n.Id);
        var own = await balances.MovementAsync(monthStart, today, visible, ct);
        decimal Sum(Func<AccountNode, bool> match, Func<Movement, decimal> value) => own.Where(m => match(leaves[m.Key])).Sum(m => value(m.Value));
        decimal OfType(AccountType type) => Sum(n => n.Type == type, m => m.Closing);

        var parties = own.Where(m => PartyTypes.Contains(leaves[m.Key].Type)).Select(m => m.Value.Closing).ToList();
        var income = -Sum(n => n.Nature == AccountNature.Income, m => m.Debit - m.Credit);
        var expense = Sum(n => n.Nature == AccountNature.Expense, m => m.Debit - m.Credit);
        var vouchers = await db.JournalEntries.CountAsync(e => e.EntryDate == today && visible.Contains(e.BranchId), ct);
        return new AccountsSummary(OfType(AccountType.Cash), OfType(AccountType.Bank), OfType(AccountType.ChequesInHand),
            parties.Where(b => b > 0).Sum(), -parties.Where(b => b < 0).Sum(), monthStart, income, expense, income - expense, vouchers);
    }

    public async Task<AccountsDashboard> DashboardAsync(CancellationToken ct = default)
    {
        const int months = 6, top = 5;
        var summary = await SummaryAsync(ct);
        var today = BusinessDate.Of(clock.UtcNow);
        var visible = (await branches.GetAsync(ct)).VisibleIds;
        var nodes = await NodesAsync(ct);
        var nature = nodes.Where(n => n.IsPostable && n.Nature is AccountNature.Income or AccountNature.Expense)
            .ToDictionary(n => n.Id, n => n.Nature);
        var resultIds = nature.Keys.ToList();

        // Income and costs per month, last six months including this one.
        var first = summary.MonthStart.AddMonths(1 - months);
        var perMonth = await db.JournalLines.AsNoTracking()
            .Where(l => visible.Contains(l.BranchId) && resultIds.Contains(l.AccountId) && l.EntryDate >= first && l.EntryDate <= today)
            .GroupBy(l => new { l.EntryDate.Year, l.EntryDate.Month, l.AccountId })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.AccountId, Net = g.Sum(l => l.Debit - l.Credit) })
            .ToListAsync(ct);
        var trend = Enumerable.Range(0, months).Select(i => first.AddMonths(i)).Select(m =>
        {
            var rows = perMonth.Where(r => r.Year == m.Year && r.Month == m.Month).ToList();
            return new DashboardMonth(m,
                -rows.Where(r => nature[r.AccountId] == AccountNature.Income).Sum(r => r.Net),
                rows.Where(r => nature[r.AccountId] == AccountNature.Expense).Sum(r => r.Net));
        }).ToList();

        // Baseline: last month up to the same day (clamped to its last day).
        var previousFrom = summary.MonthStart.AddMonths(-1);
        var previousTo = previousFrom.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(previousFrom.Year, previousFrom.Month)) - 1);
        var previous = await db.JournalLines.AsNoTracking()
            .Where(l => visible.Contains(l.BranchId) && resultIds.Contains(l.AccountId) && l.EntryDate >= previousFrom && l.EntryDate <= previousTo)
            .GroupBy(l => l.AccountId)
            .Select(g => new { g.Key, Net = g.Sum(l => l.Debit - l.Credit) })
            .ToListAsync(ct);

        // Party balances (debit positive) up to today.
        var parties = await db.Parties.AsNoTracking()
            .Where(p => p.IsActive && (p.BranchId == null || visible.Contains(p.BranchId.Value)))
            .Select(p => new { p.Id, p.Code, p.Name, p.Type, p.CreditLimit, p.LedgerAccountId })
            .ToListAsync(ct);
        var ledgerIds = parties.Select(p => p.LedgerAccountId).ToList();
        var balances = await db.JournalLines.AsNoTracking()
            .Where(l => visible.Contains(l.BranchId) && ledgerIds.Contains(l.AccountId) && l.EntryDate <= today)
            .GroupBy(l => l.AccountId)
            .Select(g => new { g.Key, Balance = g.Sum(l => l.Debit - l.Credit) })
            .ToDictionaryAsync(x => x.Key, x => x.Balance, ct);
        var rows = parties.Select(p => new DashboardParty(p.Id, p.Code, p.Name, p.Type, balances.GetValueOrDefault(p.LedgerAccountId), p.CreditLimit)).ToList();
        var owing = rows.Where(p => p.Balance > 0).OrderByDescending(p => p.Balance).ToList();
        var owed = rows.Where(p => p.Balance < 0).Select(p => p with { Balance = -p.Balance }).OrderByDescending(p => p.Balance).ToList();

        return new AccountsDashboard(summary, previousFrom, previousTo,
            -previous.Where(r => nature[r.Key] == AccountNature.Income).Sum(r => r.Net),
            previous.Where(r => nature[r.Key] == AccountNature.Expense).Sum(r => r.Net),
            trend, owing.Count, owed.Count, owing.Count(p => p.CreditLimit is > 0 && p.Balance > p.CreditLimit),
            owing.Take(top).ToList(), owed.Take(top).ToList());
    }

    private Task<List<AccountNode>> NodesAsync(CancellationToken ct) => db.AccountNodes.AsNoTracking().OrderBy(n => n.Code).ToListAsync(ct);

    private static List<StatementRow> Rows(IEnumerable<AccountNode> nodes, IReadOnlyDictionary<Guid, decimal> totals, int sign) =>
        nodes.Where(n => totals.GetValueOrDefault(n.Id) != 0)
            .Select(n => new StatementRow(n.Id, n.ParentId, n.Level, n.Code, n.Name, n.IsPostable, sign * totals[n.Id])).ToList();

    private static decimal Leaves(IEnumerable<StatementRow> rows) => rows.Where(r => r.IsPostable).Sum(r => r.Amount);

    private static (decimal Debit, decimal Credit) Sides(IEnumerable<decimal> balances)
    {
        var list = balances.ToList();
        return (list.Where(b => b > 0).Sum(), -list.Where(b => b < 0).Sum());
    }
}
