# How the accounting in eas-accounts works (in plain words)

Source: read-only look at `D:\Development\eas-accounts` (its `.ai/accounting-architecture.md`,
`docs/ACCOUNTS_MODULE.md`, `.ai/transaction-architecture.md`, `CLAUDE.md`, `CODEX_HANDOVER.md`).
Nothing in that project was changed.

---

## 1. The big idea in one paragraph

There is **one tree of accounts** (the chart of accounts) and **one ledger table**. Every customer,
vendor, employee, bank, cash box, expense and income is just a **leaf in that tree**. There is no separate
"customer balance" or "vendor balance" anywhere. When anything with money happens (sale, purchase,
payment, salary), a stored procedure writes **debit and credit rows** into the ledger against those leaf
accounts. Balances and reports are always calculated by adding up ledger rows. That is why "the ledger is
handled automatically": nobody types ledger entries for a sale; the sale's posting procedure writes them.

---

## 2. The chart of accounts: the 5 levels

| Level | What it is | Table in eas-accounts | Example |
|---|---|---|---|
| 1 | **Category** | `adCategoryAccounts` | Assets, Liabilities, Capital, Income, Expense |
| 2 | **Control account / Account head** | `adControlAccounts` | Accounts Receivable, Accounts Payable, Cash in Hand, Cash at Bank, Sales, Purchase, Staff, Inventory Control, Capital |
| 3 | **Main group** | `adMainGroupAccounts` | e.g. "Local customers", "Lahore vendors" |
| 4 | **Group** (can nest: has `ParentID`) | `adGroupAccounts` | e.g. "Wholesale customers" |
| 5 | **Account / sub-account (the leaf)** | `adAccounts` | "Ali Traders", "HBL current a/c", "Electricity expense" |

- Every leaf row in `adAccounts` carries the ids of all its parents (`CateAccID`, `CtrlAccID`,
  `MainGroupID`, `GroupAccID`), so a report can roll up to any level without walking the tree.
- **Only level 5 receives postings.** Levels 1 to 4 exist only to group and total.
- Everything is per company and branch (`compID`, `BranchID`), so each tenant has its own tree.
- Production also has an "account structure designer" (`ACC_CompanyAccountControl`) that decides how many
  levels a company uses and how deep groups go. That is why you see 5 levels in the app.

## 3. Why creating a customer or vendor "auto-creates" its ledger

In eas-accounts **a party is an account**. There is no customer table that drives the money.

What happens when you create a customer in the Sub Accounts screen:

1. You pick the head it belongs under (for a customer: **Accounts Receivable**, head 2; for a vendor:
   **Accounts Payable**, head 1; for staff: **Staff**, head 14).
2. The procedure `dbo.Insert_SubAccounts` runs:
   - takes a lock so two people cannot create the same name at once,
   - refuses a duplicate title in that company and branch,
   - gives it the next `AccID`,
   - inserts the group row and the `adAccounts` row,
   - if you typed an **opening balance**, writes one ledger row of type `AOPN` (opening) for it.
3. From now on, this customer *is* account number N. Every sale to them posts Dr N; every receipt from
   them posts Cr N. Their ledger report is simply "all ledger rows where account = N, by date".

So "it is a receivable" is not a flag on the customer. It is **where the account sits in the tree**.
A customer is receivable because it lives under the Receivables head (an asset). A vendor is payable
because it lives under the Payables head (a liability). Reports use that position to put balances in
the right place on the balance sheet.

Later the owner made a rule for the Property module that is worth copying: **one person = one account
for every role**. If a person both buys from you and sells to you, both effects net on the same account.
An unallocated payment received is simply a credit on their account (that is their advance); there is
no separate advance account.

Extra profile data (phone, CNIC, WhatsApp) can sit in another table (`Customers`, `PRP_Party`) that points
at the account (`SAccID` / `LinkedAccId`). The profile is optional; the account is what matters.

## 4. The ledger table

`dbo.Ledger`, one row per debit or credit line:

| Column | Meaning |
|---|---|
| `Acc_code` | the level 5 account (`adAccounts.AccID`) |
| `Dr`, `Cr` | two separate amount columns, never a +/- amount |
| `LG_Type` | the voucher type tag: `SALM` sale, `GRNE` purchase/GRN, `CREC` cash receipt, `CPAY` cash payment, `JVAC` journal, `AOPN` opening balance... |
| `LGID` | id of the source document within that type |
| `Folio` | human voucher number, e.g. `SALM-1042` |
| `LG_Date`, `LG_Narat` | date and narration |
| `companyId`, `branchid` | tenant |

A **voucher** = all rows with the same `LG_Type` + `LGID`. There is no voucher header table.
No balance is ever stored; reports sum the rows.

## 5. How a transaction posts automatically

Every money document has its own tables (e.g. `INV_SaleMain` / lines) and **one posting procedure**.
No C# code writes the ledger. The procedure:

1. Finds the account ids it needs. Three ways exist in eas-accounts:
   - a **mapping/control table** per company (best): `INV_SalesControl` says "sales income = account 4,
     discount = 8"; `PRP_AccountMapping` does the same for Property,
   - the user picks it on the screen (cash or bank account, vendor),
   - hard-coded ids (legacy: cash = 2, PDC = 13). This is the bad way.
2. Builds all lines (account, Dr, Cr, narration).
3. Refuses unless total Dr = total Cr.
4. Writes the rows into `dbo.Ledger`.

Example, a credit sale of Rs 10,000 to Ali Traders:

| Account | Dr | Cr |
|---|---|---|
| Ali Traders (under Receivables) | 10,000 | |
| Sales A/C (income) | | 10,000 |

Then a cash receipt of Rs 6,000 from Ali: Dr Cash in Hand 6,000 / Cr Ali Traders 6,000.
Ali's ledger now shows a 4,000 debit balance = he owes you 4,000.

Two posting patterns are approved for new work:

- **A. Balanced rebuild** (`INV_Sale_RebuildSignedLedger`) for documents that can be edited: delete the
  voucher's old rows and write the new balanced set.
- **B. Immutable voucher + reversal** (`PRP_Ledger_PostVoucher`) for money documents: once posted, never
  changed; a mistake is fixed by a reversing voucher with opposite amounts. It also writes a
  `PRP_PostingLink` row linking the voucher to its source document.

The document lifecycles used: Draft → Post (GRN), Draft → Submit → Approve → Post (new sale), and posted
with reversal (Property).

Stock is a **separate ledger** (`INV_StockLedger`: item, store, batch, qty in/out, amount in/out). Money
ledger and stock ledger are written by the same posting step but are different tables.

## 6. What eas-accounts gets wrong (so we do not copy it)

- **Hard-coded account ids** (cash = 2, customers = head 2). 85 procedures compare ids with numbers, and
  the ids are not the same in every company.
- **No voucher header**: the only link from ledger to document is `LG_Type` + `LGID` (and `LGID` is a
  `real` number). A wrong delete leaves orphan rows; this already caused duplicate cash receipt rows.
- **Edit = delete and re-insert** in legacy vouchers, so there is no audit trail.
- **No financial year, period or closing lock.** Anyone can post into last year.
- **Three opening balance fields** for the same party (`adAccounts`, `Customers`, `PurchaseParty`).
- No debit/credit notes; purchase return exists only as GRN return.
- Daily cash report only reads account 2, so cash posted to another cash account disappears from it.

## 7. Recommendation for the brass works ERP

Keep the idea, fix the defects. In short:

1. **Same 5-level tree**, but as one self-referencing table (`account_nodes` with `parent_id`, `level`,
   `nature`), tenant scoped, only level 5 postable.
2. **Party = account, created automatically.** A `parties` table (customer, vendor, employee, scrap
   buyer, karigar/contractor) with a required `ledger_account_id`. Saving a party creates its level 5
   account under the head configured for that party type. One person, one account.
3. **No hard-coded ids.** Every account a posting needs comes from an `account_mappings` table keyed by
   a name like `SALES_INCOME`, `INVENTORY_RAW_BRASS`, `SCRAP_SALES`, `SALARY_EXPENSE`,
   `EMPLOYEE_ADVANCES`, `CUSTOMERS_HEAD`, seeded when a tenant is created.
4. **Real voucher header**: `journal_entries` (type, number, date, source_type, source_id, status,
   reversal_of) + `journal_lines` (account, debit, credit, branch). Immutable after posting; corrections
   by reversal.
5. **One posting service** that every module calls with a list of lines. It checks: balanced, accounts
   are level 5, active, same tenant, and the period is open.
6. **Financial years and period lock** from day one.
7. **Separate stock ledger** by item, unit, batch and store, written in the same database transaction as
   the journal.
8. **Branch on every journal line**, so your friend's branch and his brother's branch can have separate
   P&L while sharing (or not sharing) one chart of accounts.

9. **Account types** (cash, bank, customer, vendor, employee, expense...) so screens find accounts by type,
   a **fixed top-level template**, optional fewer levels for small tenants, and **cheques as records**
   with status (`04-cash-bank-cheques.md`).

The full design is in `03-chart-of-accounts-and-ledgers.md`; every other module doc lists exactly which
debits and credits it posts.
