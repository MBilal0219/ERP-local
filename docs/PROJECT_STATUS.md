# EAS Property ERP — Project Status

> **Single source of truth for progress.** Read this file first at the start of every task.
> Update it at the end of every task (status, checkboxes in the module file, decisions log).

**Product:** **EAS ERP** — multitenant general ERP (sold by EAS — Expert Accounting Softwares). First customer: a **brass metal works** (buys brass rods, makes tap mechanisms "mora" and nozzles, sells by piece / packet of 12·144·500 / kg, sells scrap, pays daily/weekly/monthly workers). Formerly "EAS Property ERP"; the property features were removed on 2026-12-21 (see below).
**Current phase:** ERP build — Module 01 (foundation) nearly done → next Module 02 (company setup, module switches, branches). Spec: [erp-modules/README.md](erp-modules/README.md), conversion plan: [erp-modules/prompt-convert-property-app-to-erp.md](erp-modules/prompt-convert-property-app-to-erp.md).
**Last updated:** 2026-12-19

---

## ERP module board (CURRENT)

First business slice = **purchasing and selling** (01 → 02 → 03 → 04 → 05–07 → 08 → 10 → dashboard tiles). Modules 03–15 are per-company switches (module 02).

| # | Module | Spec | Status | Notes |
|---|---|---|---|---|
| 01 | Foundation: tenancy + login, RealTec theme, real-time updates | [01](erp-modules/01-foundation-tenancy-theme-realtime.md) | 🟨 | Theme + live hub built 2026-11-27. Rename to "EAS ERP" + new logo/loader + ERP sign-in and dashboard content done 2026-11-28 (`feature/erp-branding`). Live everywhere 2026-11-28 (`feature/realtime-everywhere`): every committed write is announced automatically; platform admins and the user's own session are live too. Open: branch groups on the hub (needs 02), Plesk RLS/HTTPS/WebSockets (B1–B3, B7) |
| 01d | Print engine: letterhead, band reports, PDF | [01d](erp-modules/01d-print-engine.md) | 🟨 | Print engine merged 2026-12-19 (PR #11); free document designer merged (PR #12) then replaced. **Band reports** 2026-12-20 (`feature/band-reports`), waiting for the owner's test and merge: Crystal-style reports (Top, column headings on every page, row, up to 2 groups with totals, Bottom, page footer), several templates per report (A4 / A5 / 80 mm / 58 mm, active tick, ★ default, copy fitted to another paper), 4 themes (Classic, Modern, Minimal, Compact), fields with format, date format, decimals, prefix / suffix, Sum / Count / Avg / Min / Max / running total, show-if, prompts asked at print, one designed letterhead (header, footer, watermark; scaled on A5, never on rolls). Default reports: Sale invoice, Voucher, Party ledger. Library at Administration → Reports & print; Print / PDF with a template choice on voucher, sale invoice and ledger pages. Later: reports for more modules |
| 02 | Company setup & RBAC: module switches, branches, users ↔ branches | [02](erp-modules/02-company-setup-and-rbac.md) | 🟨 | Built 2026-11-30 (`feature/company-modules-and-branches`), waiting for the owner's test and merge. `PROPERTY` switch removed 2026-12-21. Series engine (document numbering, vouchers moved onto it) 2026-12-10 (`feature/series-setup`) |
| 03 | Chart of accounts, parties, ledgers, PostingService | [03](erp-modules/03-chart-of-accounts-and-ledgers.md) | 🟨 | Built 2026-11-30 (`feature/accounts-module`), waiting for the owner's test and merge. Not built: cheques and reconciliation (04) |
| 04 | Cash, banks, cheques | [04](erp-modules/04-cash-bank-cheques.md) | 🟨 | Part 1 built 2026-12-09 (`feature/cash-bank-accounts`): Cash & bank page (`/app/accounts/cash-bank`: balances, bank branch / account no / IBAN, edit), bank details on the sub account and account forms, each branch's default cash account (Main cash to start; cash vouchers open on it). Part 2 built 2026-12-10 (`feature/cheque-register`): cheque register (`/app/accounts/cash-bank/cheques`: cards for in hand / due in 7 days / date passed / issued / bounced, filters, waiting first), receive cheque (CQR: Dr Cheques in hand / Cr party) and issue cheque (CQI: Dr party / Cr Issued cheques), cheque page with timeline, "Cheque received / issued" in the New voucher menu. Part 3 built 2026-12-10 (`feature/cheque-actions`): deposit, clear, bounce (reason + charges to party or bank charges), endorse, cancel (reverses the voucher), moves checked on the server, clear several together. Dev only: refresh cookie not Secure over plain http, so the dev server can be opened by LAN IP. Part 4 built 2026-12-10 (`feature/cash-bank-books`): cash book and bank book (all accounts or one, opening / received / paid / closing, day by day with the other side and running balance), bounced cheques by party. Part 5 built 2026-12-10 (`feature/day-book-print`): A4 voucher print on every voucher as in eas-accounts (balances per line when Account Control turns them on), cash / bank book print. Module 04 built; later: bank reconciliation, cheque books |
| 05 | Units of measure & packing | [05](erp-modules/05-units-of-measure.md) | 🟨 | Step 1 built and merged 2026-12-11 (units master, Products → Units of measure). Steps 2–4 (product unit grid, `convertToBase`, price per unit) built and merged with module 06 |
| 06 | Products, variants, BOM | [06](erp-modules/06-products-and-variants.md) | 🟨 | Steps 1–4 built 2026-12-11: categories and families, products with attributes, weight per piece, branches, the unit grid with packings and prices, versioned BOM with the standard cost per piece (merged); import from Excel (`feature/product-import`). Next: module 07 |
| 07 | Batches, stores, stock ledger (FIFO) | [07](erp-modules/07-batches-and-stock.md) | 🟨 | Built and merged 2026-12-16: stores, batches, FIFO stock ledger, opening / transfer / count documents, stock on hand, batches and stock card |
| 08 | Purchasing | [08](erp-modules/08-purchasing.md) | 🟨 | Built and merged 2026-12-17: purchase draft → post → cancel at landed cost, paid now, vendor payables with ageing. 2026-12-28 (`feature/purchase-order-grn`): purchase orders (received / to come per line, close / reopen), GRN (stock in, Cr goods received not billed), bills from GRN lines (rate difference to purchase price differences). Later: purchase returns (11), PO print |
| 09 | Production & costing | [09](erp-modules/09-production-costing.md) | 🟨 | v1 built 2026-12-23 (`feature/erp-usability`): production orders in 3 guided steps — plan from the active BOM (material needed vs in the raw store, standard cost per piece without overhead), issue material FIFO into WIP (STV: Dr WIP / Cr stock), receive finished goods at actual cost = material + contractor labour − scrap (labour to the contractor's account; scrap back into the raw store; colour / size chosen at receive); cost sheet planned vs actual with wastage; cancel puts stock and vouchers back (refused once any goods are sold or moved). Later: overhead, own-staff labour, materials with colours / sizes, part receipts |
| 10 | Sales | [10](erp-modules/10-sales.md) | 🟨 | Backend 2026-12-18 (`feature/sales`): invoice draft → post → cancel, stock out FIFO (or a chosen batch), cost and profit per line, SIV voucher (sales, discount allowed, freight, COGS / stock), received now (CRV/BRV), walk-in cash customer, credit limit and below-cost rules (warn or stop), receivables ageing. Screens: invoice list (profit, to receive), invoice form (customer or walk-in, price list, FIFO or chosen batch, live cost / profit / warnings preview), invoice detail with batches and cancel, receivables ageing, sales rules. Next: print (A4 + thermal, Urdu name). Later: quotation / order / delivery, receipt allocation screen |
| 11 | Returns | [11](erp-modules/11-returns.md) | 🟦 | After the first slice |
| 12 | Scrap sales | [12](erp-modules/12-scrap-sales.md) | 🟦 | After the first slice |
| 13 | Expenses | [13](erp-modules/13-expenses.md) | 🟦 | After the first slice |
| 14 | Payroll | [14](erp-modules/14-payroll.md) | 🟦 | After the first slice |
| 15 | Reports & live dashboard | [15](erp-modules/15-reports.md) | 🟦 | Dashboard tiles come with the first slice |

### Removed — property features (code, switch, permissions and tables removed 2026-12-21; specs kept for history)
M04 Property Setup, M04b Rate Cards, M05 Parties (property version), M06 Floor Maps, M07 Ownership, M08 Deals, M09 Money Core, M11 Leasing, M12–M16 property modules, and the Plazas & Units demo. Their specs stay in `docs/modules/` for reference; the board below is history.

---

## Status legend

| Symbol | Meaning |
|---|---|
| ⬜ | Not started |
| 🟦 | Spec ready (md written, not coded) |
| 🟨 | In progress |
| 🟥 | Blocked (see Blockers) |
| ✅ | Done (all Definition-of-Done items checked) |

---

## Module board

### Phase 1 — Foundation (built; carried into ERP module 01)

| ID | Module | Spec | Status | Notes |
|---|---|---|---|---|
| M00 | App Shell & Theme (~~teal~~ RealTec, light/dark) | [00-app-shell-theme.md](modules/00-app-shell-theme.md) | 🟨 | All DoD met; RealTec replaced teal 2026-11-27 (component colour audit clean); top-bar live badge added. Deferred: ECharts themes (with the first chart, Phase 2) |
| ERP-01 §3 | Real-time updates (SignalR hub `/api/hubs/live`, `ILiveNotifier`, `LiveService`) · [erp-modules/01](erp-modules/01-foundation-tenancy-theme-realtime.md) | — | 🟨 | Built 2026-11-27: hub + tenant groups, users/roles/plazas/units publish after commit, dashboard + users/roles/plazas lists refresh live, Live/Reconnecting/Offline badge; hub isolation tests. Open: branch groups (no branches yet), WebSockets on Plesk IIS (B7) |
| M01 | Multitenancy & Platform Admin | [01-multitenancy.md](modules/01-multitenancy.md) | 🟨 | Done + T1–T15 green locally. Open DoD: RLS on the Plesk SQL Server (B1/B2) |
| M02 | Authentication | [02-authentication.md](modules/02-authentication.md) | 🟨 | Done + tests green. Open DoD: Plesk staging over HTTPS (B1/B3) |
| M03 | Authorization (RBAC) | [03-authorization.md](modules/03-authorization.md) | ✅ | All checklist + DoD items met (2026-09-29) |

**Phase 1 exit gate:** the Two-Tenant Isolation Test Suite (M01 §Acceptance) passes 100%. → **Green locally 2026-09-29 (T1–T15, 56/56 backend tests)**; remaining open items are environment-only (Plesk staging + production SQL Server).
No business module starts before this gate is green.

### Phase 2+ — Property business modules (PARKED 2026-11-28)

| ID | Module | Status |
|---|---|---|
| M04 | Property Setup — master data, plazas, floors, portions, units, external properties · [04-property-setup.md](modules/04-property-setup.md) | 🟦 Spec ready. Demo placeholder in code ([old spec](modules/04-plazas-units.md)) is rebuilt in Stage 2 |
| M04b | Rate Cards & Standard Pricing · [04b-rate-cards.md](modules/04b-rate-cards.md) | 🟦 Spec ready |
| M05 | Parties (buyers, sellers, renters, owners, partners) · [05-parties.md](modules/05-parties.md) | 🟦 Spec ready |
| M06 | Interactive Floor Maps (viewer + Fabric.js designer) — prototype early | ⬜ |
| M07 | Ownership Ledger (chain, shares = 100%) · [07-ownership.md](modules/07-ownership.md) | 🟦 Outline only |
| M08 | Deals & Possession (sale, purchase, assignment, amendments, cancellation) · [08-deals.md](modules/08-deals.md) | 🟦 Outline only |
| M09 | Money Core (Obligations → Receipts → Allocations, advances, netting) · [09-money-core.md](modules/09-money-core.md) | 🟦 Outline only |
| M10 | Accounting & Posting Engine (COA, journal, posting rules) | ⬜ |
| M11 | Leasing & Rent Mandates · [11-leasing.md](modules/11-leasing.md) | 🟦 Outline only |
| M12 | Rent Guarantee / Entitlement | ⬜ |
| M13 | Maintenance & Service Charges | ⬜ |
| M14 | Billing & Consolidated Slips (QuestPDF, Hangfire) | ⬜ |
| M15 | Partners (capital, profit share, drawings) | ⬜ |
| M16 | Documents | ⬜ |
| M17 | Dashboard & Reports | ⬜ |

---

## ~~Phase 2 plan~~ (property — parked 2026-11-28, kept for history)

| Stage | What | State |
|---|---|---|
| 1 | Specs: M04, M04b, M05 full · M07, M08, M09, M11 outlines · D11 rules in M01/M02/M03 · permission catalog | Done 2026-10-01 — **waiting for approval** |
| 2 | Build M04 + M04b + M05 + D11 (rebuild the demo placeholder; master data, plazas, units, rate cards, parties; set-password + forced change; isolation + pricing + CNIC tests; demo seed) | After approval |
| 3 | M09 Money Core → M07 Ownership → M11 Leasing → M08 Deals (full specs first, in that order so obligations exist before leases and deals raise them) | Later |
| 4 | M10 Accounting & Posting, M14 Billing, M17 Reports, the rest | Later |

Open before Stage 2 (see the "Open points" of each spec): master data on pages or in a sheet · category vs unit type ·
frontage premium as a flag or per foot · voiding a mistaken rate version · rent rate per month.

## Current focus

1. ~~M02 — prompt 01 Step 1 (analysis)~~ done · ~~Step 2 sections A, B, C + auth part of F~~ done (2026-09-29) — awaiting review
2. M03 — permission catalog, tenant roles, HasPermission + IPermissionService, users/roles endpoints (plan D, steps 23–26)
3. M01 — provisioning + platform endpoints + Hangfire + platform-admin seed command; isolation T14/T15 (plan E, steps 27–30)
4. M00 — App/Platform shells, permission-filtered sidebar, shared building blocks; settings + platform screens (plan F, steps 34–36)

---

## Blockers / to confirm

| # | Item | Owner | Status |
|---|---|---|---|
| B1 | .NET version / hosting bundle on Plesk (need .NET 10) | Bilal → hosting admin | Open |
| B2 | SQL Server available on Plesk + version (need 2016+ for RLS); else PostgreSQL | Bilal → hosting admin | Open |
| B2a | Dev DB server is **SQL Server 2022 Express** (16.0.1200.5; RLS supported). Express caps each database at **10 GB** and limits CPU/RAM — fine for dev/test; **production edition still to confirm** (part of B2) | Bilal → hosting admin | Open |
| B3 | IIS app pool: idle timeout 0 + AlwaysRunning (for Hangfire) | Hosting admin | Open |
| B4 | Outbound HTTPS allowed (R2, email) + SMTP credentials for auth emails | Hosting admin | Open |
| B5 | Boss sign-off on stack (Angular + spartan/ui + .NET 10 + SQL Server) | Boss | Open |
| B7 | IIS **WebSocket Protocol** feature enabled on the Plesk site (SignalR falls back to long polling without it, but WebSockets are expected) | Hosting admin | Open |
| B8 | **.NET runtime 10.0.11 has CVE-2026-70159 (SignalR DoS, fixed in 10.0.13)**. The live hub runs on the shared framework, so NuGet audit cannot catch it: install ASP.NET Core runtime/SDK ≥ 10.0.13 (latest 10.0.15) on dev machines and the Plesk server before go-live | Bilal → hosting admin | Open |
| B6 | ~~ECMS secrets committed to git~~ — out of scope for this project (owner decision) | Bilal | Closed 2026-09-29 |

## Open business questions (not blocking Phase 1)

- Partners per plaza or per business? Unit-level co-ownership confirmed by boss.
- Resale before full payment: balance transfers to new buyer or transfer blocked?
- Payment allocation order (oldest first / rent before maintenance)?
- Auto-net owner maintenance against rent payout?
- Installments / pagri / token-forfeit rules needed?

---

## Decisions log

| Date | Decision | Reason |
|---|---|---|
| 2026-09-28 | Backend: ASP.NET Core Web API (.NET 10 LTS) | Windows Plesk/IIS, EAS team is .NET, native `decimal` |
| 2026-09-28 | Frontend: Angular (standalone, signals) + spartan/ui + Tailwind | Behind-login ERP; SSR not needed; team knows Angular |
| 2026-09-28 | Single site: Angular in `wwwroot`, API at `/api` | Same origin → no CORS, httpOnly refresh cookie works |
| 2026-09-28 | Multitenancy: shared DB, `TenantId` everywhere, EF named filters + SQL RLS | Defense in depth |
| 2026-09-28 | Tenants created by Super Admin only (no self-signup) | Sales-led licensing, not subscription |
| 2026-09-28 | Super admin controls bubbles, not bubble data; impersonation needs owner consent + audit | Investor trust, clean books |
| 2026-09-28 | Identity for users/passwords only; roles/permissions custom & tenant-owned | Identity roles are globally unique by name |
| 2026-09-28 | Users ↔ Tenants via `TenantMemberships` | One login can belong to several bubbles |
| 2026-09-28 | Permissions NOT in JWT; resolved server-side + cached | Small tokens, instant permission changes |
| 2026-09-28 | Jobs: Hangfire on SQL Server storage (no Redis) | Plesk Windows friendly |
| 2026-09-28 | No MediatR / AutoMapper | Commercial licenses since 2025 |
| 2026-09-28 | ~~Theme: teal primary, light/dark via `.dark` class, semantic tokens only~~ | ~~Consistent dynamic theming~~ (superseded 2026-11-27 by RealTec) |
| 2026-09-28 | Docs-first workflow: every module has an md spec with checkboxes | AI-assisted consistency |
| 2026-09-29 | Q1: Access token in memory + `Authorization: Bearer`; refresh token only in httpOnly SameSite=Strict cookie; **no CSRF tokens**; Origin check on `/api/auth/refresh` | Bearer is CSRF-immune; same-origin single site |
| 2026-09-29 | Q2: Keep `AuthSession` entity as the refresh-token family (`sid` = `AuthSession.Id`), with `TenantId?` | Cleaner revocation; enables sessions screen later |
| 2026-09-29 | Q3: "My sessions" list / revoke one device deferred (M02 §6.5a) | Not in Phase 1 spec |
| 2026-09-29 | Q4: Refresh race grace window 10 s → `401 refresh_race` without revoking; frontend serializes refresh across tabs (Web Locks) and retries refresh once after ~500 ms on `refresh_race` | Memory tokens make every tab refresh on load; avoid false theft detection |
| 2026-09-29 | Q5: Per-request `sid` session-active check (20 s positive cache, immediate on revoke) in addition to `tv` + membership | Single-device logout effective on next request |
| 2026-09-29 | Q6: Existing-user invite acceptance requires the user's password (`/invite/accept-existing`), acting as login | Token alone must not grant access to an existing account |
| 2026-09-29 | Q7: Platform admins never hold tenant memberships (separate EAS email) | Keep platform and tenant worlds apart |
| 2026-09-29 | Q8: Profile edit deferred; email change must be re-verified when built | Login identity safety |
| 2026-09-29 | ~~Q9: ECMS leaked secrets to be rotated (blocker B6)~~ | ~~Real credentials in git history~~ |
| 2026-09-29 | ECMS (Complaint project) secrets are out of scope for EAS Property ERP; B6 closed | Owner decision |
| 2026-09-29 | Secrets: dev = `dotnet user-secrets` only; prod = server-only `appsettings.Production.json` excluded from git and publish; startup validation of JWT key (≥ 32 bytes) + connection string; gitleaks pre-commit | No secret ever in repo or publish output |
| 2026-09-29 | Dev DB: new database `EASPropertyERP_Dev` (+ `EASPropertyERP_Test`) on the existing dev SQL Server, least-privilege login `eas_erp_dev_app` (db_owner on those two DBs only); never `sa` | Isolation from ECMS; least privilege |
| 2026-09-29 | Repo layout: `api/` = backend .NET solution (`src/`, `tests/`), `frontend/` = Angular workspace, `docs/` at root (supersedes `src/` + `web/` at root) | Clear backend/frontend split in one repo (owner request) |
| 2026-09-29 | ~~Repo layout: one git repo with `api/` + `frontend/`~~ → ~~**two separate git repos** `api/` and `frontend/` side by side in one folder; the root folder is a small docs repo (`docs/`, `.cursorrules`) that ignores both~~ | Owner request: backend and frontend versioned separately; single-site deploy unchanged (frontend build writes into `api/.../wwwroot`, ignored by the api repo) |
| 2026-11-28 | **Monorepo**: `api/` and `frontend/` merged into the root repo with full history (subtree merges); remote `origin` = GitHub `MBilal0219/ERP-local`, branch `master`. One root `.gitleaks.toml` combines the old allowlists; each subfolder keeps its own `.gitignore`. Old `.git` folders backed up in `D:\Development\eas-properties-git-backup\` | Owner request: one GitHub repo for the whole ERP |
| 2026-09-29 | RTL prepared but not enabled: `DirectionService` + `dir` restore in `theme-init.js`; logical Tailwind utilities mandatory | Planned Urdu locale; avoids restyling later |
| 2026-09-29 | spartan/ui 1.5 (style "vega"), Angular 22.2, Tailwind 4.3; theme tokens kept under spartan's variable names | M00 §4 rule: keep spartan names, map EAS values |
| 2026-09-29 | Frontend initial bundle budget warning raised 500 kB → 800 kB (actual 690 kB raw / 149 kB gzip) | Root toaster + CDK overlays load up front; ERP behind login |
| 2026-09-29 | Temporary signed-in landing page (`features/home/session-home`) for /app and /platform until the M00 App/Platform shells exist | Needed to exercise login / switch / logout end to end |
| 2026-09-29 | ~~Emails via in-process queue~~ → emails via **Hangfire** job; job payload encrypted with Data Protection | Retries + durability; no raw one-time tokens stored in plain text in HangFire tables |
| 2026-09-29 | Hangfire dashboard `/jobs` behind a 30-min httpOnly `/jobs` cookie issued by `POST /api/platform/jobs-session` (platform admins; re-checked every request) | A browser navigation cannot carry the in-memory Bearer token |
| 2026-09-29 | Default deny enforced at startup: `EndpointSecurityValidator` refuses to start if a tenant action lacks `[HasPermission]`/`[AllowAnyTenantUser]` or a platform action lacks the PlatformAdmin policy | M03 §5.1 "fails build-time review" made automatic |
| 2026-10-01 | **D1** Master data first: every reused value (floor level, portion/block, category, unit type …) is a tenant-owned master with its own screen, picked from dropdowns; no free text, no hard-coded enums for business lists | Boss-confirmed final requirement |
| 2026-10-01 | **D2** Rate cards keyed by plaza + floor level + category, separately for rent and sale; optional corner % and frontage/road-facing % premiums; standard amount = area × rate × (1 + premiums) | Boss-confirmed |
| 2026-10-01 | **D3** A rate change creates a new dated version (EffectiveFrom/EffectiveTo); never overwritten or deleted | Boss-confirmed |
| 2026-10-01 | **D4** Agreements snapshot their pricing: rate-card version id, rate, area, premiums, standard amount, agreed amount, variance | Boss-confirmed |
| 2026-10-01 | **D5** Agreed price may be higher than standard freely; lower only with a reason and permission `Pricing.ApproveDiscount`; variance stored and reported | Boss-confirmed (answers the open question "can agreed be below standard") |
| 2026-10-01 | **D6** Rate changes apply to new agreements only; existing leases/sales keep their price; rent changes only by lease escalation or amendment; report "agreements below current standard rate" | Boss-confirmed (answers the open question "re-price existing agreements") |
| 2026-10-01 | **D7** Sale is not a field on the unit — it is a Deal that transfers ownership (unit-level chain, partial shares); rent is not a field on the unit — it lives on a Lease | Boss-confirmed |
| 2026-10-01 | **D8** Ownership ≠ Possession ≠ Occupancy: separate records with their own dates; no occupant field on the unit | Boss-confirmed |
| 2026-10-01 | **D9** Standard rent pricing applies to company-owned or company-managed units; owner-managed units (management mode OWNER_MANAGED) only record the lease rent, no company receivable | Boss-confirmed |
| 2026-10-01 | **D10** Rent and sale create Obligations (Obligations → Receipts → Allocations) so ledgers, receipts and reports work later | Boss-confirmed |
| 2026-10-01 | **D11** Tenant creation: super admin either sets the first user's password or sends an invite; an admin-set password forces a change at first login (audit `user.password.set_by_admin`); first user = tenant Owner; the owner can invite users or create accounts directly under the same rule | Boss-confirmed |
| 2026-10-01 | Stage 1 specs written: M04 Property Setup, M04b Rate Cards, M05 Parties (full); M07, M08, M09, M11 (outlines); D11 in M01 §5.1 / M02 §6.7a / M03 §6; Phase 2 permission codes in M03 §4 | Docs-first; Stage 2 builds only after approval |
| 2026-10-01 | ~~M04 first cut (rent, sale price, occupant, typed floor, fixed type list on the unit)~~ is a demo placeholder and will be rebuilt, not patched (D1, D7, D8) | Boss decision |
| 2026-10-01 | Owner rule: **master data first** — every reusable value (floor, portion, category, role, organization…) is its own master list and is picked from a dropdown in forms | Correct reporting, billing and ledgers later |
| 2026-10-01 | Owner requirements recorded for pricing and sales (per-sq-ft rate cards by category with dated history, standard vs agreed rent, sale with estimated vs final price, ledger-ready) — see M04 §5.1; not built yet | Stated before the demo; to be specified and built next |
| 2026-10-01 | Owner requirement: on tenant creation the super admin can set the first user's password or send an invite; that user can invite or directly create other users — not built yet (only invite exists) | Faster onboarding |
| 2026-10-01 | **M04 Plazas & Units** first cut built for the owner demo (spec `docs/modules/04-plazas-units.md` written after the fact; backend tests still owed) | Demo at 14:00 |
| 2026-10-01 | Dev seed: demo accounts admin@gmail.com (super admin), bilal@gmail.com (owner), ali@gmail.com (Admin), sara@gmail.com (Viewer) in tenant "Bilal Properties" with sample plazas/shops; all dev seed users sign in with `DevSeed:Password` — the seeder sets the hash directly, bypassing the password policy. **Development only** | Owner request: simple demo logins |
| 2026-10-01 | **Organization** added as a platform master record (customer company); every tenant belongs to one (`Tenants.OrganizationId`, required). Existing tenants were backfilled with an organization of the same name. Naming rule updated: Organization = company, Tenant = its workspace | Owner request: organizations are managed on their own screen and picked (or created) in the tenant form |
| 2026-10-01 | Tenant form: organization chosen from a searchable dropdown (`app-entity-select`, spartan popover + command) that can create a new organization by name inside the list | Owner request: create at run time without leaving the form |
| 2026-10-01 | ~~Create/edit in side drawers (sheets)~~ → **all data entry on routed pages with their own URL** (`…/new`, `…/:id/edit`, `users/invite`, `users/:id`). Sheets stay only for the mobile sidebar | Owner request; pages are linkable and survive reload |
| 2026-10-01 | **Delete everywhere, one flow**: row action / detail button → confirm popup → API → toast (`ConfirmService.remove`). The API refuses with a reason when dependants exist (organization with tenants, role assigned to users) | Owner request; consistent and safe |
| 2026-10-01 | Delete semantics: Organization and Tenant = **soft delete** (`DeletedAt`; tenant also `Status = Closed` → members locked out, code freed by filtered unique index); tenant user = membership + roles removed, login and audit kept; role = hard delete; audit logs are never deletable | Master records are referenced by other rows and by audit history; tenant data must stay recoverable |
| 2026-10-01 | List loading state is a **table-shaped skeleton** with the list's real column headers (`app-table-skeleton`), not a card with bars | Owner request |
| 2026-10-01 | **Full-page loader** from first paint until the first screen is ready (`#app-splash` in index.html, removed after the first navigation). Plays `public/splash/loader.json` (Lottie, re-tinted to `--primary` at run time) when present, otherwise a built-in teal skyline animation | Owner request: reload showed a blank page during session restore |
| 2026-10-01 | Sidebar always starts open (collapse lasts for the current page load only) | Owner request |
| 2026-11-27 | **RealTec theme replaces teal**: RealTec semantic values in `styles.css` under the same spartan variable names (light = paper/ink, dark = navy + cyan) plus RealTec extras exposed in `@theme inline` (`bg-surface-2`, `bg-success-soft`, `text-warning-text` …); AG Grid theme reads the same variables; components stay token-only (audit clean) | ERP brand (module 01 §2); one token system |
| 2026-11-27 | **SignalR for live updates**: one hub `/api/hubs/live` (`[Authorize]`); the server adds each connection to `tenant:{tid}` from the validated token (clients never pick groups); `TenantResolutionMiddleware` checks session/membership/tenant status on connect and refuses platform tokens; `?access_token=` accepted only on the hub path; connections close when their 15-min token expires (`CloseOnAuthenticationExpiration`) and the client reconnects with a refreshed token | Built into .NET, works on IIS/Plesk; tenant isolation decided server-side |
| 2026-11-27 | Live events are published by the write services **after** `SaveChanges`/commit through `ILiveNotifier` (topics `users.changed`, `roles.changed`, `plazas.changed`, `dashboard.changed`); payload = topic + ids + time only; publishing never throws | Never announce uncommitted data; never leak data the receiver could not read through the API |
| 2026-11-27 | Frontend `core/live/LiveService`: one connection per tenant session (start after login, stop on logout, restart on tenant switch), automatic reconnect with backoff, `live.reconnected` makes pages re-fetch after a gap; pages use `liveRefresh(...)` + `ResourceState.refresh` (no skeleton, no jump) and show an "Updated just now" pulse; `@microsoft/signalr` pinned to **10.0.11** (matches the ASP.NET Core 10.0.11 server) and lazy-loaded so the initial bundle stays under budget | Spec module 01 §3; consistent UX |
| 2026-11-27 | Pinned `System.Security.Cryptography.Pkcs` 10.0.15 in Infrastructure (MimeKit + SqlClient pull vulnerable 10.0.0, CVE-2026-84008); hub tests use `Microsoft.AspNetCore.SignalR.Client` 10.0.15 (10.0.11 depends on the vulnerable SignalR.Common) | Warnings-as-errors (NU1902/NU1903) broke a fresh restore |
| 2026-11-28 | **Product direction changed: the app becomes "EAS ERP", a general multitenant ERP; first customer a brass metal works.** New module board = the 15 modules in `docs/erp-modules/`. Property features are parked behind a `PROPERTY` module switch (module 02), not deleted; property Phase 2 Stage 2 will not be built. C# namespaces/project names stay `EAS.PropertyERP.*` for now | Owner decision; the foundation (tenancy, auth, RBAC, theme, live hub) carries over unchanged |
| 2026-11-28 | **EAS ERP branding**: new mark ("E" as three ledger lines + data point, `shared/components/app-logo`, token colours only) used in the sign-in panel, sidebar, `favicon.svg` and the splash; `public/splash/loader.json` is original Lottie artwork generated by `frontend/scripts/make-splash-loader.py`. Sign-in panel and dashboard describe the ERP (buy/sell in any unit, FIFO stock, cash/bank/cheques, ledgers, live); plazas route, menu entry, dashboard tiles and platform plaza counts removed from the UI (code kept for the PROPERTY switch). Demo tenant renamed "Bilal Brass Works" (code unchanged), no plaza seed. JWT issuer and Data Protection app name stay `EAS.PropertyERP` (changing them would sign everyone out / orphan keys) | Owner request: remove property content, show what the ERP does |
| 2026-11-28 | **Live everywhere**: `LiveChangesInterceptor` (EF SaveChanges + transaction interceptor) collects every Added/Modified/Deleted row and publishes after the commit (inside an explicit transaction only after `Commit`, nothing on rollback/failure); `LiveChangeMap` maps rows to topics — tenant rows → `tenant:{id}` (+ `dashboard.changed`), account rows (user, memberships, roles, sessions) → `user:{id}` (`me.changed`, `sessions.changed`), platform rows → `platform` (`tenants.changed`, `organizations.changed`, `audit.changed`, `dashboard.changed`); an unmapped tenant table raises `{kebab-name}.changed`, so new modules are live with no extra code. Manual publish calls removed from services | Owner request: "kuch bhi change ho UI foran update ho"; one mechanism instead of per-service calls that can be forgotten |
| 2026-11-28 | Hub groups: tenant sessions join `tenant:{tid}` + `user:{uid}`; platform sessions (now allowed on the hub path only) join `platform` + `user:{uid}`; pre-auth never connects | Platform screens and per-user events need their own groups; still chosen server-side from the token |
| 2026-11-28 | Frontend: `LiveSessionSync` re-reads `/me` 300 ms after `me/permissions/tenant/sessions.changed` (server caches clear right after commit) → menu/buttons follow new permissions at once, an open page whose permission was removed returns to the dashboard (`requiredPermissions`), deactivated/suspended/revoked sessions are signed out by the interceptor. All lists, details, audit logs and both dashboards refresh quietly; edit pages reload only when there are no unsaved edits, otherwise show "Changed by someone else — Reload" (`app-changed-elsewhere`) | Live updates must never overwrite what a user is typing |
| 2026-11-28 | **My account → Sessions** (M02 §6.5a, modelled on nexa-bee's account sessions): list my devices, sign out one or all others; available to every user (own data only, under `/api/auth`) in both tenant and platform shells. Bulk revocations (`ExecuteUpdate`, invisible to the interceptor) publish `sessions.changed` themselves | Owner request: a separate section where users see and control their sessions |
| 2026-11-30 | **Module folders** (NestJS style): every module has its own folder in each layer — `Core/<Module>`, `Infrastructure/Persistence/Configurations/<Module>`, `Modules/<Module>/<Feature>` + `<Module>Module.cs`, `Api/Modules/<Module>/<Feature>`, frontend `features/<module>`; URLs `/api/<module>/…` and `/app/<module>/…` | Owner: nothing may mix up |
| 2026-11-30 | Modules are a code catalog (`ErpModules`) + `TenantModules` rows; permissions of a module that is off are granted to nobody (owner included); `[RequireModule]` answers 403 `module_disabled`; a role keeps hidden permissions until the module is on again | Module 02 |
| 2026-11-30 | Branches: users tied by `UserBranches`, owner / `Branches.ViewAll` reach all; `X-Branch-Id` (top-bar switcher) only narrows; a record of another branch is 404 | Module 02 |
| 2026-11-30 | Chart of accounts: one tree, groups can nest, accounts on levels 4–8 (standard 5); type and nature inherited; codes automatic (`1-01-03-02-0007`); seeded nodes can be renamed, not moved or deleted | Deeper than eas-accounts so later modules fit |
| 2026-12-07 | Account heads: a group under a General group picks its kind (customers, vendors, banks…); parties choose their head (default from Account mappings) and can move to another head of the same kind | Owner: several heads per party type, as in eas-accounts |
| 2026-12-07 | Account Control: Category › Control › Main group › Group › Account read off the chart tree (IsControl flag), rules enforced only when switched ON, level migration / flex recode with preview, Structure Designer with audits and history, account types / countries / currencies and sale persons on the sub account form | Owner: implement eas-accounts' Account Control flow and screens, mapped onto our tree |
| 2026-12-07 | **Teal theme back**: the property app's teal palette is active again in `styles.css`; the RealTec block is kept there, commented, to switch back later | Owner |
| 2026-12-07 | **Compact density** (teal colours kept): set once through spartan config (`provideHlmCardConfig({ size: 'sm' })`) and the shared `app-form-section`; helm sources stay as generated; grid rows 34 px. **One form layout**: `app-page-header` with Cancel/Save on top (submit via `form="<id>"`), sections in `app-form-section`; lists on `hlm-item`, chips on `hlmBadge`, buttons on `hlmBtn`. Indigo + brass and two green palettes were tried and dropped; colours to be revisited later | Owner: less spacing; new colours "mza nai aya", keep the old theme for now |
| 2026-12-07 | **UI rule**: screens are built from spartan-ng helm components only (added switch, tabs, item with the spartan CLI); no hand-made switches, tabs or cards, no per-page colour/shadow/arbitrary text-size classes; one PageHeader everywhere | Owner: proper shadcn, consistent and professional |
| 2026-11-30 | Vouchers are immutable: reversal only, DB trigger blocks update/delete of ledger lines; numbers per type and financial year under a lock; all lines of a voucher carry its branch, so every branch balances alone | Module 03 |
| 2026-11-30 | No closing voucher: closing a year only locks it; the balance sheet computes retained earnings and profit of the year | Module 03 |
| 2026-11-30 | **D11 built** (`feature/admin-set-password`): owner or super admin may set a first password; no session starts until the user has chosen their own | M02 §6.7a |
| 2026-12-07 | **Universal tenant** (`feature/universal-tenant`), modelled on eas-accounts' "company 7 is the provider" rule: EAS's own testing tenant has `ReceivesNewModules` on, so every available module is on and each new module is switched on there at the next start; a module switched off by hand stays off. Client tenants get a module only when the super admin switches it on. Its owner (`maint@eas.local`) signs in without a forced change. Created by `seed-universal-tenant` (server) or user-secrets `UniversalTenant` (dev) | Module 02 §1a |
| 2026-12-09 | **Sky theme** replaces teal (owner's reference dashboard): cool grey-blue page, white rounded cards (`--radius` 0.75rem), sky brand `#0b78c0`, amber/violet/coral chart colours, light and dark, only in `styles.css`. The money dashboard follows the reference layout with our data (income trend, cash position gauge, profit bars, party tiles, needs attention, parties panel, latest vouchers) | Owner's pick |
| 2026-12-10 | **VenueOS theme** replaces sky (owner's `venueos_design_system.md`): Light Greige canvas `#F5F1E9`, white cards with `#E3E5E1` borders and no heavy shadows, Deep Teal `#0F4C4C` actions, Teal Soft `#DCE9E6` selections, Warm Gold `#C8A66A` only as `--brand-gold` hairlines, `--hero` tokens for dark-teal banners, semantic success/warning/error from the doc. Dark mode derived from the same teal. Only in `styles.css` (+ favicon, voucher print) | Owner's pick |
| 2026-12-11 | **Reference-dashboard polish** (colors kept): `--canvas` beige under sidebar and page (no panel, no dividing line), `--background` white so outline buttons and active tabs are white, every text input/select/textarea white with the `--input` border (one unlayered rule in `styles.css`, `src/app/ui` untouched), header a white floating bar in a sticky canvas strip (pages scroll under it), pill buttons/tabs/search, smaller sidebar-to-content gap, dashboard 4-column grid from `xl` with icons and count pills on card titles | Owner's reference image |
| 2026-12-11 | **Module 05 step 1: units of measure** (eas-accounts M172 rules). Four groups, each unit "1 X = n Y" with a fixed factor to the smallest unit; standard set of 19 seeded per tenant; guards on the smallest and on used units; PRODUCTS module available (`Products.View/Manage`); page Products → Units of measure. Product units, packings and prices come with module 06 | Module 05 |
| 2026-12-11 | **Module 06 steps 1–2: products** (eas-accounts M172 item units). Category tree, families, products with type, SKU, Urdu name, attributes, weight per piece and branches; unit grid of standard units (own factor per product when the unit allows it) and the product's own packings; price per unit on Retail / Wholesale / Dealer (empty = base × factor); `convertToBase` (`GET api/products/{id}/convert`): 2 Gross = 288 Pcs. Pages: Products, Categories & families. BOM and Excel import next | Module 06 |
| 2026-12-11 | **Module 06 step 3: bill of materials** (eas-accounts PRD_BomMain / additional rates). Versions per made product, one in use; materials in their own units with the scrap they leave; labour per piece or per hour; overheads per piece or % of material. Cost per piece = (material + labour + overhead − scrap value) ÷ output, live while editing (`POST …/boms/preview`); a made material costs its own BOM, others their new **cost rate**; loops refused; used products and units guarded. Page: product → Bill of materials | Module 06 |
| 2026-12-11 | **Module 06 step 4: import from Excel** (ClosedXML; eas-accounts has none). Template with Products, Units, Help and Lists sheets and drop-downs. The preview runs each row through the product form's checks and saves nothing. The import creates the new categories, families and products in one transaction or none. Existing SKUs are skipped, so a fixed file can be uploaded again. One audit entry per file. Page: Products → Import from Excel | Module 06 |
| 2026-12-18 | **Toasts and notifications** (owner: "jo bhi kaam ho, successful ho ya error, sb pr"). Errors toast from one HTTP interceptor; every audited action fans out to a bell for members who may see the record (actor gets a read "You …" copy); failed saves are recorded for the one who tried; inbox page `/app/notifications`; live `notifications.changed`; 90 days kept | Users must see the result of every action and what others did |
| 2026-12-09 | **One way to add an account**: the chart's "New account" and "Add account under it" open the sub account form (`/app/accounts/sub-accounts/new?head=…`), which hands party heads to the party form; the chart form keeps groups and editing | Owner: account creation must be consistent |
| 2026-12-09 | **Sidebar and URLs follow the same groups**: Accounts → Chart of accounts (tree, heads, sub accounts, parties: `/app/accounts/chart/*`), Transactions (vouchers, ledger: `/transactions/*`), Reports (`/reports/*`), Accounts setup (financial years → types & currencies → levels → designer → control → mappings: `/setup/*`); exactly one menu item is highlighted, the closest route | Owner: know where each piece of work lives; two items were lit on one page |
| 2026-12-09 | **Account codes are eas-accounts flex codes**: digits only, no dashes; each node's own part is 3 digits (001–999) after its parent's code, groups and accounts sharing one sequence per parent (Assets `1`, Main cash `1001001001002`). Assigned on save, never typed. Migration `AccountFlexCodes` renumbers existing charts in their current order. Replaces `1-01-03-02-0007` (2026-11-30) | Owner: account codes like eas-accounts |
| 2026-12-09 | **Module 04 cheques**: issued cheques go through Issued cheques until cleared (two steps); a received cheque has its own Deposited step; received cheques can be endorsed to a vendor; bounce charges are asked each time (party or Bank charges expense) | Owner answers before building module 04 |
| 2026-12-18 | **Labels print from the browser** (module 06b step 3): exact `@page` sizes, SVG codes with bars rounded to the printer's dots, the printer's offset applied; printer profiles per branch; every print is logged (a cancelled print dialog is logged too, the browser cannot tell); a printed template is kept and can only be switched off | No print agent to install on shop PCs; thermal 203 dpi printers need whole-dot bars to scan |
| 2026-12-19 | **One print engine on the server** (module 01d): the API builds the printed HTML for every document; the browser prints it from a window opened on the click, and the PDF comes from headless Chrome (PuppeteerSharp, the installed Chrome / Edge, at most 3 pages at once, every outside request blocked except the bundled Urdu font). Thermal page length is measured from the document. Print settings live per company and document kind; a title equal to the default is stored empty | Browser print and PDF must match; Urdu Nastaliq must print the same on every PC; no print agent to install |
| 2026-12-19 | **Document designer: a free page, template + data = document** (module 01d), replacing the block designer before merge: every element is its own, placed in mm and layered by list order; one server renderer draws both the designer's page and the PDF; in print a table flows and pushes what is under it down, repeating its heading on new pages (owner chose "push down"); sample data only, kept apart from the template; real prints keep the built-in design until documents are bound to templates (owner's choice) | Owner asked for a Canva / Figma-like designer for every company, with English and Urdu side by side and dynamic tables |
| 2026-12-19 | **Print designer: templates edited on the page, body in blocks** (module 01d): a company keeps several print templates (from Blank or a ready design, or a copy) and each document chooses one; the letterhead is placed freely, the body parts only change text size, hide or move up / down (no free x / y), so the table still grows with the lines; Reset back to the ready design; watermark off by default and never on rolls; settings stored as validated JSON on the existing rows | Owner asked to edit on the preview itself and to design own templates from blank, like the label templates; a free x / y body would break with varying line counts |
| 2026-12-20 | **Band reports replace the free-canvas designer** (module 01d): a report is a pack of templates on bands (Top, list headings / row / groups, Bottom, page footer); elements are placed freely inside a band, lists grow row by row and headings repeat on every page; module settings only pick a report (no mapping screen); values a module lacks are asked when printing; one letterhead designed once for every A4 / A5 template | Owner found the drawing-app designer too complex and asked for a simple Crystal Reports-like flow that still covers every report pattern (document, list, grouped list, ledger) |
| 2026-12-21 | **Property module removed**: plazas / units API and screens, `PROPERTY` switch, `Plazas.*` permissions (and their role grants and user overrides), the sidebar page, live topic, tenant plaza / unit limits, and the `Plazas`, `Units` and `UserPlazaAccess` tables (migration `RemoveProperty`). Specs in `docs/modules/` stay as history. Module tests now use PRODUCTS (and SIDEBAR_DESIGN) instead of PROPERTY | Owner decision: the product is an ERP; parked property code was only cost |
| 2026-12-21 | **Sales tax, dated rates with snapshots** (`feature/sales-tax`): one company switch (off by default) and a rate list by start date (Accounts → Sales tax); a rate is never edited, a change is a new rate. Products may carry their own Tax % (empty = company rate, 0 = exempt). Sale and purchase lines copy the rate of their date when saved; sale Cr `OUTPUT_TAX`, purchase Dr `INPUT_TAX`, not in stock cost. Invoice print has Sales tax, Tax % / Tax per line and customer NTN / STRN. Later: further tax and WHT, after the owner talks to the accountant | Owner asked for changeable rates while every old rate stays on record |
| 2026-12-21 | **Spartan data table replaces AG Grid**: `app-data-grid` keeps its inputs, now a spartan helm table + TanStack Table v9 (sorting ascending first, pages of 50, optional search, Columns menu and row checkboxes); the 25 lists only changed their `ColDef` import; `ag-grid-angular` / `ag-grid-community` removed | Owner asked for the spartan data table (needed for bulk actions and exports ahead); one table look, spartan components only |
| 2026-12-23 | **List export + data table per the setproduct table guide**: every list's toolbar has Export (Excel with real numbers, or PDF on the letterhead through the print engine, always portrait on the paper chosen in Reports & print (A4 / B5 / A5; more columns = smaller text, nothing outside the letterhead's body, no page footer); rows as shown, all pages, filtered and sorted) and View (row height compact/comfortable, columns); chosen rows get a bar (count, select all, export, clear, `[gridBulk]` actions) and Shift+click ranges; footer shows "Showing 1–10 of 23", rows per page, page n of m; row height, rows per page and hidden columns are kept per page in the browser. `POST api/print/list/{excel\|pdf}` (any tenant user: the rows come from their own screen); at most 20,000 rows, a PDF 3,000. Server-paged lists fetch all pages for export; platform pages have no export B5 paper added everywhere (designer, letterhead preview, print menu). | Owner asked for list export (next central service) and a table that follows the guide; one export for every list instead of one per page |
| 2026-12-23 | **Modern teal theme** replaces VenueOS beige: cool grey canvas `#F2F4F7` with white cards, slate text (`#0F172A` / body `#334155` / muted `#64748B`), livelier teal `#0F766E` actions (dark mode `#2DD4BF`), distinct status hues (success green, warning amber, info blue, danger red), colourful charts (teal, amber, indigo, rose, sky; grey for previous periods). KPI cards: icon in a tinted square and a real headline number (the compact card size had shrunk it to text-sm); page titles text-2xl. Only `styles.css`, stat card, page header, favicon | Owner: pages looked washed out, wanted something modern |
| 2026-12-23 | **Item master parity with eas-accounts**: an empty SKU takes the next **ITM-** number (new series "Product code", never resets; a typed SKU still works); product gains brand, H.S. code, minimum level (≤ reorder), preferred vendor (an active vendor party), scan required, external QR and a picture (own table `ProductImages`, PNG/JPEG/WebP ≤ 512 KB, RLS 028). Form: Picture & QR card with the system QR (JSON id/SKU/barcode/name), opening stock card on new products (posts an opening stock document after the save), packings marked **Dual** (than + gaz, line sets the size; one per product). Scan-required products are refused from the sale/purchase product dropdown (the scan box adds them). List: search by barcode and brand, filters vendor / tracking / status, Brand and Vendor columns, row actions Print barcode, Print QR, Product info print (A4 sheet with picture, fields, units, barcode and QR), Product ledger | Owner: add what eas-accounts item master has (+ ChatGPT notes on dual units) |
| 2026-12-23 | **Item master follow-ups**: Product info print goes through the print engine on the company letterhead (`POST api/print/products/{id}`, paper of Reports & print → lists); Print QR is a 60×70 mm card. Prints no longer carry the browser's own header/footer (page address, date): the engine fills the page margin boxes. Print labels: a tick per line (and tick all) instead of delete; only ticked lines print. Opening stock takes an expiry (the batch keeps it). Vendor mode single / multi-vendor batch (multi turns batches and scanning on). One dual packing per product is now a server rule. "Suit (pieces) bhi" adds a Suit packing (1 Suit = n gaz) on the same product, not a variant per colour. Scan required also applies to stock documents | Owner: finish every remaining point; labels untick instead of delete; no URL on prints; letterhead on the product profile |
| 2026-09-29 | Permission catalog sync backfills Admin/Viewer of existing tenants with NEW codes only | Owners' deliberate removals must stick across restarts |
| 2026-09-29 | Owner role cannot be assigned or edited; owner = membership flag + Owner role row (M01 §5 step 5) | Ownership transfer is its own flow (deferred) |
| 2026-09-29 | MaxUsers counts active + invited members; deactivated members free a seat | Invites reserve seats |
| 2026-09-29 | Transfer ownership deferred (no stub endpoint) | M03 §6 allows deferring; a stub would fail the default-deny review anyway |
| 2026-09-29 | `UserRoles`/`UserPlazaAccess` have composite FK (TenantId, UserId) → TenantMemberships | Roles only for members of the same tenant, enforced by the DB |
| 2026-09-29 | Lists: AG Grid client-side for small lists; audit logs page server-side via `app-pager` | AG Grid server-side row model is Enterprise-only |
| 2026-09-29 | Hangfire pulled a vulnerable Newtonsoft.Json 11.0.1 → pinned 13.0.4 | Warnings-as-errors caught NU1903 |
| 2026-09-29 | Auth rate limits split per IP: credential endpoints 10/min, session endpoints (refresh/me/logout/switch) 60/min; login +10/min per email | 10/min for refresh+me would lock out offices sharing one IP |
| 2026-09-29 | Auth audit placement: tenant-session events → tenant `AuditLog`; tenant-less events (failed login, platform login, password reset) → `PlatformAuditLog` | No tenant is known for those events |
| 2026-09-29 | Emails sent through an in-process queue (Channel + BackgroundService) until Hangfire lands | Forgot-password timing must not reveal account existence; SMTP failures never fail requests |
| 2026-09-29 | Lockout returns the same `invalid_credentials` error as a wrong password | Do not reveal account existence/lock state |
| 2026-09-29 | Isolation tests run on real SQL Server (`EASPropertyERP_Test`); until tenant business tables exist, the tenant-owned `AuditLog` is the test subject and a test-only probe controller stands in for tenant endpoints | RLS cannot be tested on InMemory; M03 roles endpoints do not exist yet |
| 2026-09-29 | Password reset uses Identity token provider (not a custom table); reset link carries email + token | Spec M02 §6.6; fewer tables |
| 2026-09-28 | OpenFGA NOT used in Phase 1; in-app RBAC behind `IPermissionService` | Needs separate service + Postgres/MySQL (no SQL Server), Docker not available on Windows Plesk; tuple sync overhead; needs are tenant RBAC + plaza scope. Revisit if a buyer/renter portal needs relationship-based access |

---

## Update protocol (for humans and AI)

At the **end of every task**:
1. Tick completed checkboxes in the module's md file.
2. Update the module row status above.
3. Add any new decision to the Decisions log (date + reason).
4. Add new open questions / blockers to their tables.
5. Update **Last updated** date.
6. Never delete history — strike through (`~~text~~`) superseded decisions and add the new one.
