# Module 02: Company setup, branches and RBAC

The property app already has roles, a permission catalog (`Permissions.cs`, codes like `Users.View`),
server-side `[HasPermission]` checks, a permission matrix screen and user invites. This module adds what
the ERP needs on top: modules switched on per company, branches, and users tied to branches.

## Who does what
| Who | Does |
|---|---|
| Super admin (you, platform) | Creates the organization and tenant (company), sets limits, **turns modules on/off** for it |
| Company admin (tenant owner) | Creates branches, roles and users; gives roles to users; ties users to branches |
| User | Sees only enabled modules, only allowed actions, only their branches |

## 1. Modules per tenant
```
modules              code (ACCOUNTS, CASH_BANK, PRODUCTS, STOCK, PURCHASING, PRODUCTION, SALES, RETURNS,
                           SCRAP, EXPENSES, PAYROLL, REPORTS, POS later), name, depends_on (codes)
tenant_modules       tenant_id, module_code, enabled, enabled_at, enabled_by       -- global table, platform only
```
- Turning on a module turns on what it depends on (SALES needs PRODUCTS, STOCK, ACCOUNTS).
- Turning off hides it and blocks its API; it never deletes data.
- First enable of ACCOUNTS seeds the chart-of-accounts template (module 03).
- Platform screen: tenant detail page gets a "Modules" tab with switches.

## 2. Permissions = module + action
- Keep the existing catalog convention `{Module}.{Action}` and add the ERP modules with actions
  `View, Create, Edit, Delete, Post, Approve, Reverse, Export` as needed, e.g. `Sales.View`,
  `Sales.Create`, `Sales.Post`, `Sales.Reverse`, `Accounts.Manage`, `Reports.ViewProfit`.
- Each permission belongs to a module. A role can only contain permissions of **enabled** modules; the role
  editor lists only those. A permission whose module is off is treated as not granted.
- Special rights: `Branches.ViewAll` (owner sees every branch), `Prices.BelowCost`, `Returns.WithoutInvoice`,
  `Periods.PostToLocked`.

## 3. Branches
```
branches         id, tenant_id, code, name, address, phone, is_head_office, is_active
user_branches    tenant_id, user_id, branch_id, is_default
```
- Every business row carries `branch_id`. A user without `Branches.ViewAll` only sees rows of their
  branches (server-side filter in services + Dapper `WHERE BranchId IN @Branches`).
- Branch switcher in the top bar next to the company switcher (default branch from `user_branches`).
- Your friend = owner with `Branches.ViewAll`; his brother = branch manager of branch 2 only.

## 4. Backend checks on every call
- Order on each tenant endpoint: authenticated → tenant from token → **module enabled** → permission →
  branch allowed → record belongs to tenant (404 otherwise).
- Implement module check as a filter attribute `[RequireModule("SALES")]` reading a cached
  `tenant_modules` lookup; branch check in a shared `IBranchScope` service.
- Hiding menu items is only for convenience. The server is the authority.

## 5. Screens
1. Platform → Tenant → Modules tab (switches).
2. Settings → Branches (list, new, edit).
3. Settings → Users: add branch assignment.
4. Settings → Roles: permission matrix grouped by enabled module.

## Done when
- A user of branch 2 calling a branch 1 invoice id gets 404.
- Turning SALES off hides the menu and every `/api/sales/*` call returns 403 with a clear message.

## Built (2026-11-30)
Modules: `GET/PUT /api/platform/tenants/{id}/modules[/{code}]` (platform tenant page → Modules card). Branches: `/api/branches`,
`/api/users/{id}/branches`; screens Settings → Branches, branch card on the user page, branch switcher in the top bar. New tenants
get a head office and ACCOUNTS. Business modules use `IBranchScope` (Core/Company) and `[RequireModule]`; the app refuses to start
when a module permission is used without it. Live events stay on the tenant group (ids only; each client re-fetches its own branches).

## 1a. Universal tenant (built 2026-12-07, `feature/universal-tenant`)
EAS's own testing company, like company 7 in eas-accounts: every module goes there first, then the super admin switches it on
for whichever client needs it, and each client's owner gives rights to their own users.
- `tenants.ReceivesNewModules`. Platform tenant page → Modules card → "Receives new modules"
  (`PUT /api/platform/tenants/{id}/receives-new-modules`). Turning it on switches on every available module now.
- `NewModulesSync` (startup, every environment): for each such tenant, switches on every available module it has never had a
  switch for. A deploy that makes a module available lands it there first. A module switched off by hand stays off, and so does
  anything that needs it.
- The owner role holds every permission, including future ones, so nothing else has to be granted.
- Creation: server `EAS.PropertyERP.Api.exe seed-universal-tenant` with `UniversalTenant__Email` / `UniversalTenant__Password`;
  development: the same keys in user-secrets (seeded at start). Tenant code `eas-universal`, organization "EAS (internal)". The
  owner signs in without a forced password change and gets no email. Running it again changes nothing.

## 6. Document numbering — series engine (built 2026-12-10, `feature/series-setup`)

One numbering engine for every document of every module (eas-accounts' `INV_SeriesSetup`, but shared instead of one table per module, and with its reset / branch columns actually honoured).

| Part | What |
|---|---|
| Tables | `DocumentSeries` (type, branch or all branches, name, prefix, suffix, digits 3–8, reset, active, remarks) and `DocumentSeriesCounters` (series + period key → last number). RLS script `008_series_tables.sql` |
| Number | `Prefix + zero-padded counter + Suffix`. Prefix/suffix tokens: `{FY}` (2627), `{YYYY}`, `{YY}`, `{MM}` from the document date |
| Reset | Never / every financial year (pattern needs `{FY}`) / every month (needs `{MM}` and a year), so a reset can never repeat a number |
| Which series | The branch's own active series, else the one for all branches. One active series per type and branch. None active → the document is refused (`series_missing`), never a typed-in number |
| Taking a number | `SeriesService.NextAsync` inside the document's transaction, under an app lock on the series: no gaps, no duplicates. `GET /api/series/next?type=&branchId=&date=` only previews (the voucher form shows it) |
| Guards | Prefix + suffix unique across series (numbers cannot clash); a used series cannot be deleted or change its reset (turn it off, add a new one) |
| Defaults | A type with no series gets `TYPE-{FY}-00000`, every financial year — the old voucher format. Voucher types carry on from the old `VoucherSequences` counters (now read-only) |
| Types | `DocumentTypes` in Core: the nine voucher types now; each module adds its own (sales invoice, GRN, …) |
| Screen | Settings → Series setup (`Settings.Manage`), laid out as eas-accounts' Series Setup: form left (type, name, branch, reset rule, prefix, suffix, digit length, current counter read-only, token buttons, dashed preview, active, remarks), configured series right; a row click edits it |
| Tests | `SeriesTests` (defaults + preview + tenant isolation; branch series, monthly reset, guards, fallback, refusal) |
