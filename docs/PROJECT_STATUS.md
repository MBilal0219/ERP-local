# EAS Property ERP — Project Status

> **Single source of truth for progress.** Read this file first at the start of every task.
> Update it at the end of every task (status, checkboxes in the module file, decisions log).

**Product:** Multitenant Property ERP for plaza owners / investors (sold by EAS — Expert Accounting Softwares).
**Current phase:** Phase 1 — Foundation (Multitenancy + Authentication + Authorization + App Shell/Theme)
**Last updated:** 2026-10-01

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

### Phase 1 — Foundation (CURRENT)

| ID | Module | Spec | Status | Notes |
|---|---|---|---|---|
| M00 | App Shell & Theme (teal, light/dark) | [00-app-shell-theme.md](modules/00-app-shell-theme.md) | 🟨 | All DoD met; one checklist item deferred: ECharts themes (with the first chart, Phase 2) |
| M01 | Multitenancy & Platform Admin | [01-multitenancy.md](modules/01-multitenancy.md) | 🟨 | Done + T1–T15 green locally. Open DoD: RLS on the Plesk SQL Server (B1/B2) |
| M02 | Authentication | [02-authentication.md](modules/02-authentication.md) | 🟨 | Done + tests green. Open DoD: Plesk staging over HTTPS (B1/B3) |
| M03 | Authorization (RBAC) | [03-authorization.md](modules/03-authorization.md) | ✅ | All checklist + DoD items met (2026-09-29) |

**Phase 1 exit gate:** the Two-Tenant Isolation Test Suite (M01 §Acceptance) passes 100%. → **Green locally 2026-09-29 (T1–T15, 56/56 backend tests)**; remaining open items are environment-only (Plesk staging + production SQL Server).
No business module starts before this gate is green.

### Phase 2+ — Business modules (NOT STARTED — specs will be written later)

| ID | Module | Status |
|---|---|---|
| M04 | Property Setup (Plaza → Floor → Unit, geometry, external properties) | ⬜ |
| M05 | Parties (buyers, sellers, tenants, partners) | ⬜ |
| M06 | Interactive Floor Maps (viewer + Fabric.js designer) — prototype early | ⬜ |
| M07 | Ownership Ledger (chain, shares = 100%) | ⬜ |
| M08 | Deals & Possession (sale, purchase, assignment, amendments, cancellation) | ⬜ |
| M09 | Money Core (Obligations → Receipts → Allocations, advances, netting) | ⬜ |
| M10 | Accounting & Posting Engine (COA, journal, posting rules) | ⬜ |
| M11 | Leasing & Rent Mandates | ⬜ |
| M12 | Rent Guarantee / Entitlement | ⬜ |
| M13 | Maintenance & Service Charges | ⬜ |
| M14 | Billing & Consolidated Slips (QuestPDF, Hangfire) | ⬜ |
| M15 | Partners (capital, profit share, drawings) | ⬜ |
| M16 | Documents | ⬜ |
| M17 | Dashboard & Reports | ⬜ |

---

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
| 2026-09-28 | Theme: teal primary, light/dark via `.dark` class, semantic tokens only | Consistent dynamic theming |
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
| 2026-09-29 | ~~Repo layout: one git repo with `api/` + `frontend/`~~ → **two separate git repos** `api/` and `frontend/` side by side in one folder; the root folder is a small docs repo (`docs/`, `.cursorrules`) that ignores both | Owner request: backend and frontend versioned separately; single-site deploy unchanged (frontend build writes into `api/.../wwwroot`, ignored by the api repo) |
| 2026-09-29 | RTL prepared but not enabled: `DirectionService` + `dir` restore in `theme-init.js`; logical Tailwind utilities mandatory | Planned Urdu locale; avoids restyling later |
| 2026-09-29 | spartan/ui 1.5 (style "vega"), Angular 22.2, Tailwind 4.3; theme tokens kept under spartan's variable names | M00 §4 rule: keep spartan names, map EAS values |
| 2026-09-29 | Frontend initial bundle budget warning raised 500 kB → 800 kB (actual 690 kB raw / 149 kB gzip) | Root toaster + CDK overlays load up front; ERP behind login |
| 2026-09-29 | Temporary signed-in landing page (`features/home/session-home`) for /app and /platform until the M00 App/Platform shells exist | Needed to exercise login / switch / logout end to end |
| 2026-09-29 | ~~Emails via in-process queue~~ → emails via **Hangfire** job; job payload encrypted with Data Protection | Retries + durability; no raw one-time tokens stored in plain text in HangFire tables |
| 2026-09-29 | Hangfire dashboard `/jobs` behind a 30-min httpOnly `/jobs` cookie issued by `POST /api/platform/jobs-session` (platform admins; re-checked every request) | A browser navigation cannot carry the in-memory Bearer token |
| 2026-09-29 | Default deny enforced at startup: `EndpointSecurityValidator` refuses to start if a tenant action lacks `[HasPermission]`/`[AllowAnyTenantUser]` or a platform action lacks the PlatformAdmin policy | M03 §5.1 "fails build-time review" made automatic |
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
