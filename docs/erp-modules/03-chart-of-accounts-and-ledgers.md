# Module 03: Chart of accounts, parties and ledgers (the accounting core)

Build this right after company setup and RBAC (module 02). Every other module posts through it.

## Why the tree exists (in plain words)
The tree is a filing cabinet for money. Every rupee movement goes into one exact drawer, the level 5
account. Levels 1 to 4 only group drawers so reports can add them up at any level:
- Assets → Current assets → Cash and bank → Cash in hand → *Main branch cash*
- Assets → Current assets → Cash and bank → Banks → *Meezan Bank A/c*
- Assets → Current assets → Receivables → Customers → *Ali Traders*
- Liabilities → Current liabilities → Payables → Vendors → *Rod Supplier X*

The balance sheet reads the top level (total assets), the owner can ask for "all cash and bank" or one bank,
and the P&L adds up everything under Income and Expenses. All of this comes from one journal table, with no
separate code per report. The tree holds rupee amounts only; hours, quantities and attendance live in their
own modules, which work out the amount and then post it here.

## Improvements over eas-accounts
1. **Fixed template for the top levels.** Levels 1-3 are seeded per tenant and locked (`is_system`).
   Tenants add only levels 4-5 (and may add level 3 under a few allowed nodes).
2. **Account types instead of hard-coded numbers.** Each account has a `type`: `CASH`, `BANK`,
   `CHEQUES_IN_HAND`, `ISSUED_CHEQUES`, `CUSTOMER`, `VENDOR`, `EMPLOYEE_PAYABLE`, `EMPLOYEE_ADVANCE`,
   `CONTRACTOR`, `SCRAP_BUYER`, `INVENTORY`, `INCOME`, `EXPENSE`, `EQUITY`, `GENERAL`. Screens look accounts
   up by type ("all CASH and BANK accounts of my branch"); postings use `account_mappings` keys.
3. **Fewer levels when not needed.** A small tenant can skip level 4: a level 5 account may sit directly
   under a level 3 node. Reports still roll up correctly because they follow `parent_id`.
4. **Branch on every journal line**, not a duplicate tree per branch. P&L per branch = filter by branch.
5. **Cheques as records** with status, so clearing and bouncing post automatically (module 04).

## Purpose
- A 5-level chart of accounts per tenant.
- Customers, vendors, employees and other parties get their ledger account automatically.
- One posting service writes balanced, immutable vouchers. Balances are never stored.

## Screens
1. **Chart of accounts tree**: expand/collapse 5 levels, add child, rename, deactivate. Show balance per node
   (computed).
2. **Account mappings** (settings): for each system key, pick the level 5 account or level 4 head.
3. **Parties**: customers, vendors, employees, scrap buyers, contractors. Saving one creates its account.
4. **Journal voucher**: manual Dr/Cr entry (for adjustments), cash payment, cash receipt, bank transfer.
5. **Ledger view**: pick any account, date range, see opening, rows, running balance, closing.
6. **Financial years and periods**: open, lock, close.

## Account heads (built 2026-12-07)
A head is a group with a **kind** (customers, vendors, banks, cash, inventory…), like eas-accounts' account heads.
- A group created under a General group picks its kind ("Kind of head" on the group form). Under a typed group it
  inherits the kind. Allowed kinds follow the category: customers/banks/cash are assets, vendors/contractors are
  liabilities, and so on (`AccountHeadTypes`). An empty group you added can change its kind.
- A party chooses its head on the party form (e.g. Local customers, Export customers). The head in Account mappings
  is the default. Changing the head later moves the ledger account. Codes change, history stays.
- In the chart, a party's account moves only under a head of its own kind. A group holding party accounts moves only
  where they keep their kind.
- Account mappings: a "new … go under" key accepts only a head of that kind.
- API: `GET /api/accounts/parties/heads?type=Customer`, `headId` on create/update party, `type` on create/update group.
- Screens (eas-accounts' flow in this app's look): **Account heads** (`/app/accounts/chart/heads`: every group that can
  hold accounts, kind, account count, balance; head form with Save/Cancel on top, Enter moves on, Enter on the last
  field saves) and **Sub accounts** (`/app/accounts/chart/sub-accounts?head=`: pick a head, see its accounts and balances,
  open a statement; "New sub account" with opening balance Dr/Cr and Save and new). A party head (customers,
  vendors…) sends the user to the party form with that head chosen.
- A plain account can be created with an opening balance (`openingBalance`, `openingDate`, `branchId` on
  create), posted against Opening balances with source `ACCOUNT_OPENING` (reversible like a party opening).


## Account Control (built 2026-12-07)
eas-accounts' Company Control Panel › Account Control, mapped onto our tree (owner's choice: no separate level tables).
- **Levels** are read off the tree: a group flagged `IsControl` is a **Control** (head); everything above a control is a
  **Category** (levels 1–2 and "category groupings"); under a control, depth 1 is the **Main group**, deeper ones are
  **Groups/subgroups**; postable nodes are **Accounts**. The seeded level-4 groups are controls; the migration marked
  existing charts the same way. A control has a dashboard balance type (Receivable / Payable / None).
- **Settings** (`AccountControlSettings`, one row per company; none = defaults, "DEFAULTS · UNSAVED"): control ON/OFF
  (OFF = legacy, rules only reported), use main group, use group, max group depth 1–10, require all enabled levels,
  allow accounts directly under a control. Form options: account type (class), extra details, country, currency
  (quick add), sale person label, multiple sale persons, sale person controls. Print: day book balance (stored only;
  the day book print comes later).
- **Rules when ON** (`AccountStructure`): no account under a category; none directly under a control unless allowed;
  groups only as deep as the enabled levels; no control inside a control. Applied to new groups/accounts, moves, party
  heads (the heads list hides what cannot hold accounts) and party head changes.
- **Screens** (`/app/accounts/setup/control`): Level configuration · Chart of accounts (order ↑↓ by swapping codes, search,
  pager, print/PDF, CSV) · Migration & recode (preview, 30-minute token tied to the chart, confirm, apply, discard).
  Level migration moves accounts up to the deepest allowed group (or the control) and removes emptied groups; a name
  already there, a party of another kind, a mapped or standard group blocks the row. Flex recode renumbers every code.
  Account ids and the ledger never change.
- **Structure Designer** (`/control/designer`): metrics per level, data health, dashboard totals; tree with detail pane
  and "+ next level under this"; Hierarchy audit; Change history (latest 500 audit entries); Posting account audit;
  print/CSV.
- **Hierarchy levels** (`/control/levels`): list per level with parent, status filter, and a form that picks the place
  step by step (Category › Control › Main group › Parent group). **Types & currencies** (`/control/masters`): account
  types (with a type-wise accounts report), countries, currencies with the PKR rate.
- Sub account and party forms show the switched-on options; a party's ledger account carries them, its contact details
  come from the profile.
## Tables

```
account_nodes
  id, tenant_id, parent_id (null for level 1), level (1..5), code (flex code: digits only, parent code + own 3 digits, e.g. 1001001001002), name, name_ur,
  nature (ASSET | LIABILITY | EQUITY | INCOME | EXPENSE)  -- inherited from level 1
  type (see account types above), is_postable (true only for leaf accounts), is_system, is_active, is_frozen,
  party_id (null unless this account belongs to a party), created_at, created_by
  unique (tenant_id, parent_id, name)

account_mappings
  tenant_id, key, account_node_id          -- e.g. key = 'SALES_INCOME'
  primary key (tenant_id, key)

parties
  id, tenant_id, branch_id (null = all branches), type (CUSTOMER | VENDOR | EMPLOYEE | SCRAP_BUYER | CONTRACTOR | OTHER),
  name, phone, cnic, address, credit_limit, ledger_account_id (not null), is_active

fiscal_years   id, tenant_id, start_date, end_date, status (OPEN | CLOSED)
fiscal_periods id, fiscal_year_id, month, status (OPEN | LOCKED)

journal_entries                              -- the voucher header eas-accounts lacks
  id, tenant_id, branch_id, voucher_type (SALE, PURCHASE, CREC, CPAY, JV, PAYROLL, ...),
  voucher_no (per tenant + type + year sequence), entry_date, narration,
  source_type, source_id,                    -- which document created it
  status (POSTED | REVERSED), reversal_of_id, reversed_by_id,
  created_by, created_at

journal_lines
  id, journal_entry_id, tenant_id, branch_id, account_node_id, debit, credit, narration,
  party_id (copy, for fast party reports)
  check (debit >= 0 and credit >= 0 and (debit = 0 or credit = 0))
```

## Seeded tree per new tenant (editable afterwards)

```
1 ASSETS
  2 Current assets
    3 Cash and bank
      4 Cash in hand    -> 5 Main branch cash, 5 Branch 2 cash, 5 Petty cash   (type CASH)
      4 Banks           -> 5 <one per bank account>                          (type BANK)
      4 Cheques in hand -> 5 Cheques in hand                                  (type CHEQUES_IN_HAND)
    3 Receivables
      4 Customers   <- every CUSTOMER party account is created here
      4 Scrap buyers<- SCRAP_BUYER parties
      4 Employee advances <- one account per employee for advances
    3 Inventory
      4 Stock       -> 5 Raw brass rods, 5 Other raw material, 5 Work in progress,
                       5 Finished goods, 5 Scrap / brass sand stock
  2 Fixed assets    -> 3 Machinery -> 4 Lathes -> 5 ...
1 LIABILITIES
  2 Current liabilities
    3 Payables
      4 Vendors     <- every VENDOR party account
      4 Contractors <- job-work / karigar accounts
      4 Salaries payable <- one account per employee
    3 Issued cheques -> 4 -> 5 Issued cheques (type ISSUED_CHEQUES)
    3 Other payables -> 4 Utilities payable, 4 Rent payable
1 EQUITY -> 2 Owner capital -> 3 Capital -> 4 Capital -> 5 Owner capital, 5 Drawings
1 INCOME
  2 Sales      -> 3 Product sales -> 4 Sales -> 5 Sales (per branch if wanted)
  2 Other income -> 3 Scrap sales -> 4 -> 5 Scrap sales; 5 Discount received
1 EXPENSES
  2 Cost of sales -> 3 COGS -> 4 -> 5 Cost of goods sold, 5 Scrap cost
  2 Production    -> 3 Labour -> 4 -> 5 Direct wages, 5 Overtime
  2 Operating     -> 3 Premises -> 4 -> 5 Rent, 5 Electricity, 5 Gas
                  -> 3 Staff -> 4 -> 5 Salaries, 5 Overtime, 5 Bonus
                  -> 3 Selling -> 4 -> 5 Discount allowed, 5 Freight out
```

Mapping keys to seed: `CASH_DEFAULT`, `CUSTOMERS_HEAD`, `VENDORS_HEAD`, `SCRAP_BUYERS_HEAD`,
`EMPLOYEE_ADVANCES_HEAD`, `SALARIES_PAYABLE_HEAD`, `CONTRACTORS_HEAD`, `INV_RAW`, `INV_WIP`, `INV_FG`,
`INV_SCRAP`, `SALES_INCOME`, `SALES_RETURNS`, `SCRAP_SALES`, `COGS`, `DISCOUNT_ALLOWED`,
`DISCOUNT_RECEIVED`, `WAGES_EXPENSE`, `OVERTIME_EXPENSE`, `SALARY_EXPENSE`, `PRODUCTION_LABOUR_APPLIED`,
`OPENING_BALANCE_EQUITY`, `ROUNDING`.

## Automatic party account (the part you asked about)

```
savePartyWithAccount(party):
  begin transaction
    head = account_mappings[headKeyFor(party.type)]   -- CUSTOMERS_HEAD, VENDORS_HEAD...
    account = insert account_nodes(parent = head, level = 5, name = party.name, is_postable = true)
    party.ledger_account_id = account.id ; insert party ; account.party_id = party.id
    if party.opening_balance != 0:
       post voucher OPENING: Dr/Cr party account, opposite side OPENING_BALANCE_EQUITY
    for EMPLOYEE also create: advance account under EMPLOYEE_ADVANCES_HEAD
                              payable account under SALARIES_PAYABLE_HEAD
  commit
```

- Employees: earned salary and overtime are credited to Liabilities → Payables → Salaries payable →
  *employee*; an advance is debited to Assets → Receivables → Employee advances → *employee* and cleared when
  payroll deducts it; the cost shows in the P&L under Expenses → Salaries and wages / Overtime (module 14).
- Renaming the party renames the account. Deleting a party with ledger rows is refused; deactivate instead.
- One person, one account: if a vendor also buys scrap from you, use the same party and same account.
- Opening balance lives only in the ledger (one place, unlike eas-accounts' three).

## Posting service (every module calls this)

```
postVoucher({tenantId, branchId, type, date, narration, sourceType, sourceId, lines[]})
  - refuse if no lines, or sum(debit) != sum(credit) (round to 2 decimals)
  - refuse if any account is not level 5, inactive, frozen or of another tenant
  - refuse if the date's fiscal period is LOCKED
  - assign voucher_no from a locked sequence row (no MAX+1)
  - insert header + lines in the same transaction as the document's own save
reverseVoucher(id, reason)
  - copy lines with debit/credit swapped, link both ways, mark original REVERSED
```

Rule: no module writes `journal_lines` directly. No module stores a balance.

## Balances and reports from this module
- Account balance on a date = opening (lines before date) + sum(debit - credit) for ASSET/EXPENSE, the other
  way round for LIABILITY/EQUITY/INCOME.
- Trial balance = every level 5 balance, rolled up through `parent_id` to levels 1-4.
- Party ledger = journal lines for the party's account with running balance.

## Build steps
1. Migrations for the tables above, tenant scoped, with indexes on `(tenant_id, account_node_id, entry_date)`.
2. Seed tree + mappings in the tenant-creation flow (super admin enables the Accounting module).
3. Chart of accounts tree API + screen.
4. Posting service with tests: balanced, unbalanced refused, locked period refused, reversal.
5. Parties screen with automatic account creation.
6. Cash receipt, cash payment, journal voucher screens (they only build lines and call the service).
7. Ledger view and trial balance.

## Done when
- Creating a customer shows a new account under Customers in the tree.
- A JV that does not balance cannot be saved.
- Trial balance total Dr = total Cr for any date.

## Built (2026-11-30)
- API `/api/accounts/…`: `chart` (+ `options`, `move`), `mappings`, `fiscal-years`, `parties`, `vouchers` (+ `reverse`), `ledger/{accountId}`,
  `reports/{trial-balance, profit-and-loss, balance-sheet, summary}`. Screens under `/app/accounts/…`; money tiles on the dashboard.
- Accounts may sit on levels 4–8; groups nest freely from level 3. Template: `Modules/Accounts/Chart/ChartTemplate.cs`
  (`SystemKey` per node, so re-seeding adds only what is missing). Mapping keys: `Core/Accounts/AccountMappingKeys.cs`.
- Other modules post with `IPostingService.PostAsync` inside their own transaction and find accounts with `AccountMappingService.ResolveAsync`.
- Voucher types typed by users: JV, CRV, CPV, BRV, BPV, CTV, OPN (opening: the other side is added automatically).
- Tests: `IsolationTests/Accounts/AccountsTests.cs`.
