# Module 15: Reports (daily, monthly, P&L, ledgers)

All reports read the journal (`journal_entries` + `journal_lines`) and the stock ledger. Nothing reads a
stored balance. Every report filters by tenant, branch (one, several, or all) and date range, and exports to
PDF and Excel.

## Daily
- **Day book**: every voucher of the day with lines.
- **Daily cash and bank report**: opening, receipts, payments, closing for every account under Cash and bank
  (not only one fixed account, which is the eas-accounts mistake).
- **Daily sales / purchases / production summary**: quantities by product and unit, amounts.
- **Today's receivables collected and payables paid.**

## Monthly
- **Profit and loss** by month, with columns per branch:
  Sales − Sales returns = Net sales; − Cost of goods sold = Gross profit; + Scrap sales and other income;
  − Production overhead, wages, salaries, rent, electricity and other expenses = Net profit.
  Built by rolling level 5 INCOME and EXPENSE accounts up the tree, so any new expense head appears by itself.
- **Balance sheet** (assets, liabilities, equity) on a date.
- **Trial balance** at any level 1-5.
- **Payroll summary** and **expense by head**.

## Ledgers
- **Any account ledger** with opening, running balance, closing (from module 03).
- **Party ledgers**: customer, vendor, employee, scrap buyer, contractor; printable statement for WhatsApp.
- **Receivables and payables ageing** (0-30, 31-60, 61-90, 90+ days) using allocations.

## Stock and production
- Stock on hand by product, unit, batch, store, with value at batch cost.
- Batch-wise profit: sales of each batch, its cost, its margin (shows old stock sold at new price).
- Production cost sheet, yield and scrap %, cost per piece trend.
- Slow-moving stock, reorder list.

## Dashboard (owner's first screen, real time)
Tiles: today's sales, cash and bank balances, receivables, payables, this month's profit so far, cheques due,
top products, stock alerts, latest activity. It **updates live**: every post (sale, receipt, purchase,
expense, payroll) publishes `dashboard.changed` through the SignalR hub (module 01, section 3) for the
tenant and branch, and the dashboard re-fetches only the tiles affected. One endpoint
`GET /api/dashboard/summary?branchId=` returns all tiles from the journal and stock ledger (Dapper, tenant
and branch filtered); a user without `Branches.ViewAll` only gets their branches.

## Build steps
1. Ledger and trial balance query layer (one function: balances by account and period, rolled up).
2. P&L and balance sheet on top of it.
3. Day book, cash report, party ledgers and ageing.
4. Stock, batch and production reports.
5. Dashboard.

## Done when
For any month, P&L net profit equals the change in equity from the balance sheet (excluding capital and
drawings), and trial balance debits equal credits.
