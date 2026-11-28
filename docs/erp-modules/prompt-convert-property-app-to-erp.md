# Prompt: convert the property app into the brass works ERP (selling and purchasing first)

Paste everything below the line into your coding assistant (Claude Code, Cursor) opened at
`D:\Development\eas-properties`. Copy the `erp-modules` folder into `eas-properties/docs/erp-modules/` first.

---

You are working in `D:\Development\eas-properties`: a multitenant app (ASP.NET Core .NET 10 API in `api/`,
Angular 22 + spartan/ui + Tailwind v4 in `frontend/`, SQL Server with row-level security). It was built as a
Property ERP. Authentication, multitenancy (organizations → tenants), platform super admin, roles,
permissions and audit are done and tested. We are turning it into a general multitenant ERP whose first
customer is a brass metal works (buys brass rods, makes tap mechanisms "mora" and nozzles, sells in pieces,
packets of 12 / 144 / 500 and by kg, sells scrap brass, pays daily/weekly/monthly workers).

## Read first, and follow
1. `.cursorrules` — every rule there still applies (tenant from JWT only, RLS for every tenant table,
   composite FKs, `[HasPermission]` on every endpoint, ProblemDetails, audit, decimal(18,2), spartan only,
   semantic colour tokens only, component size limits, routed pages for data entry, ConfirmService deletes,
   docs-first with checkboxes).
2. `docs/PROJECT_STATUS.md` and `docs/ARCHITECTURE.md`.
3. `docs/erp-modules/README.md` and the module files 00-15. They are the spec. Where a module file and
   `.cursorrules` disagree, `.cursorrules` wins for technical rules, the module file wins for business rules.
   If something is unclear, stop and ask; do not invent accounting policy.

## What to keep, what to park
- Keep: everything under auth, platform, tenancy, access (users, roles, permissions, audit), the shell,
  shared components, data grid, theme service, jobs.
- Park the property features (plazas, units): move their menu entries behind a `PROPERTY` module switch
  (module 02) instead of deleting code. Do not build more property features.
- Rename the product to "EAS ERP" in titles, emails and docs. Leave C# namespaces and project names as they
  are for now.
- Update `docs/PROJECT_STATUS.md`: new module board = the 15 ERP modules, old property modules listed as
  parked. Log the decision with today's date.

## Work in this order, one module per task, each ending green (build + tests) and docs updated
1. **Module 01 – foundation**: RealTec theme in `frontend/src/styles.css` (light `:root`, dark `:root.dark`,
   values from `realtec-color-tokens.css`), extra tokens exposed in `@theme inline`, AG Grid theme reading the
   variables; then the SignalR live hub (`/api/hubs/live`, tenant and branch groups from the token,
   `ILiveNotifier` publishing after commit) and `core/live/live.service.ts` on the client; the dashboard
   page subscribes and refreshes.
2. **Module 02 – company setup and RBAC**: `Modules` catalog + `TenantModules` (platform tab with switches),
   `[RequireModule]` filter, permissions grouped by module, role editor showing only enabled modules,
   `Branches` + `UserBranches`, branch switcher, `Branches.ViewAll`, server-side branch scoping.
3. **Module 03 – accounts**: `AccountNodes` (5 levels, types, seeded template on first enable),
   `AccountMappings`, `Parties` with automatic account creation, `JournalEntries` / `JournalLines`,
   `PostingService` (balanced, leaf accounts only, same tenant, open period, sequence numbers, reversal),
   fiscal years/periods, chart-of-accounts tree screen, journal voucher, account ledger, trial balance.
   Tests: unbalanced refused, cross-tenant account refused, locked period refused, reversal mirrors lines,
   party creation creates its account under the mapped head.
4. **Module 04 – cash, banks, cheques**: cash/bank accounts by type, receipts, payments, transfers, cheque
   records with status events and their postings.
5. **Modules 05-07 – units, products (with variants), batches/stores/stock ledger** (FIFO, batch cost).
6. **Module 08 – purchasing**: purchase (GRN + bill) draft → post, landed cost, batches created, vendor
   payment with allocation, vendor ledger. Posting exactly as the module file's table.
7. **Module 10 – sales**: invoice in any unit, price lists, FIFO batch allocation and COGS, credit limit,
   customer receipt with allocation, customer ledger, printable invoice. Posting exactly as the module file.
8. Live dashboard tiles (module 15 dashboard section) for sales, purchases, cash and bank, receivables,
   payables — updating through the hub.

Production, returns, scrap, expenses, payroll and the full report set come after this slice.

## Rules for every task
- Database changes only through EF migrations, each new tenant table with its RLS script in
  `Infrastructure/Persistence/Rls/` and a `.down.sql`.
- New permissions appended to `Permissions.cs` with their module; startup sync handles the catalog.
- Money: `decimal(18,2)`; quantities `decimal(18,3)`; base-unit quantities on every stock line.
- No ledger writes outside `PostingService`; no stored balances; posted documents are reversed, not edited.
- Publish a live event after every successful post (`sales.invoice.posted`, `purchase.posted`,
  `cash.changed`, `stock.changed`, `dashboard.changed`).
- Every screen: loading skeleton, empty and error states, light and dark, RTL-safe utilities.
- At the end of each task: list changed files, tests run and their result, tick the module checkboxes, update
  `PROJECT_STATUS.md`. Never mark something done that was not built and run.
