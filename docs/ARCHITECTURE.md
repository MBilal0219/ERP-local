# EAS Property ERP — Architecture Reference

> Stable decisions. Changes here must also be logged in `PROJECT_STATUS.md → Decisions log`.

## 1. Product in one paragraph

A multitenant ERP sold by EAS to plaza owners / property investors. Each customer (**Tenant**) gets an isolated bubble containing their users, roles, plazas → floors → units, partners, buyers, renters, deals, rent, maintenance, slips and accounts. EAS **Super Admins** create and manage bubbles but do not work inside them.

> Naming: **Tenant** = the customer organization (the bubble). A person renting a shop is a **Renter/Lessee** in code, never "Tenant", to avoid confusion.

## 2. Stack

| Layer | Choice |
|---|---|
| API | ASP.NET Core Web API, **.NET 10 LTS**, C# |
| ORM | EF Core 10 (writes/CRUD) + Dapper (reports, ledgers) |
| DB | SQL Server 2016+ with Row-Level Security (fallback: PostgreSQL via Npgsql — pending B2) |
| Auth | ASP.NET Core Identity (`IdentityUserContext<AppUser, Guid>` — users only) + JWT access token + rotating refresh token (httpOnly cookie) |
| Authorization | Custom tenant-owned Roles + Permission codes, dynamic `[HasPermission]` policies |
| Jobs | Hangfire (SQL Server storage) |
| PDF | QuestPDF |
| Validation | FluentValidation |
| Mapping | Manual / Mapster (no AutoMapper, no MediatR) |
| Files | Cloudflare R2 `tenants/{tenantId}/...` (fallback local disk per tenant) |
| Frontend | Angular (latest, standalone, signals, zoneless-ready), reactive forms |
| UI | spartan/ui (helm + brain) + Tailwind CSS, teal theme, light/dark |
| Grids | spartan data table: helm table + TanStack Table (`shared/components/data-grid`); large lists page on the server with `app-pager` |
| Charts | ngx-echarts |
| Maps | SVG + d3-zoom (viewer), Fabric.js (designer) |
| Hosting | Windows Plesk / IIS, single site; Angular in `wwwroot`, API under `/api` |

## 3. Solution structure

```
eas-properties/                             # workspace folder (root git repo = docs + rules only)
├── docs/                                   # THIS folder — specs & status (docs-first)
├── api/                                    # BACKEND — own git repo; .NET solution (EAS.PropertyERP.slnx)
│   ├── src/
│   │   ├── EAS.PropertyERP.Api/                # Program.cs, controllers, middleware, filters
│   │   │   ├── Controllers/Auth/               # login, refresh, logout, me, select/switch tenant
│   │   │   ├── Controllers/Platform/           # super-admin endpoints (/api/platform/*)
│   │   │   ├── Controllers/Tenant/             # tenant-scoped endpoints (/api/...)
│   │   │   ├── Middleware/                     # TenantResolutionMiddleware, ExceptionMiddleware
│   │   │   └── wwwroot/                        # Angular build output (not committed)
│   │   ├── EAS.PropertyERP.Core/               # cross-cutting abstractions (no EF)
│   │   │   ├── Tenancy/                        # ITenantContext, ITenantOwned, TenantStatus
│   │   │   ├── Security/                       # Permissions catalog (constants), ICurrentUser
│   │   │   ├── Auditing/                       # IAuditLogger, AuditAction
│   │   │   └── Common/                         # Result<T>, Error, Guard, Clock
│   │   ├── EAS.PropertyERP.Infrastructure/
│   │   │   ├── Persistence/                    # AppDbContext, configurations, migrations
│   │   │   │   ├── Interceptors/               # TenantSessionContextInterceptor, AuditInterceptor
│   │   │   │   └── Rls/                        # *.sql — RLS predicate + policy scripts
│   │   │   ├── Identity/                       # AppUser, token services, password services
│   │   │   ├── Jobs/                           # Hangfire setup, tenant-aware job base
│   │   │   └── Email/                          # SMTP sender, templates
│   │   └── EAS.PropertyERP.Modules/            # business modules (Phase 2+), one folder each
│   │       ├── Tenancy/                        # tenant provisioning, memberships, settings
│   │       ├── Access/                         # roles, permissions, user management
│   │       └── Platform/                       # tenant admin (only place allowed IgnoreQueryFilters)
│   ├── tests/
│   │   ├── EAS.PropertyERP.IsolationTests/     # Two-Tenant Isolation Suite (Phase 1 gate)
│   │   └── EAS.PropertyERP.ScenarioTests/      # business scenarios (S1, C2, R5 …) Phase 2+
└── frontend/                               # FRONTEND — own git repo; Angular workspace (build output → api/src/EAS.PropertyERP.Api/wwwroot)
    └── src/app/
        ├── core/        # auth, tenant, theme, http interceptors, guards, layout shell
        ├── shared/      # reusable components, pipes (money, date), directives (*hasPermission)
        ├── ui/          # spartan helm components (generated) — single location
        └── features/
            ├── auth/        # login, select-tenant, forgot, reset, accept-invite
            ├── settings/    # users, roles, profile
            ├── platform/    # super-admin: tenants list/create/detail
            └── dashboard/
```

## 4. Tenancy model (summary — details in M01)

- **Tenant-owned tables** implement `ITenantOwned` → `TenantId` NOT NULL, EF named query filter `"Tenant"`, SQL RLS filter + block predicates, composite FKs `(TenantId, XId)`.
- **Global tables** (no tenant filter, accessed only through Auth/Platform services): `Tenants`, `AspNetUsers` (AppUser), `TenantMemberships`, `RefreshTokens`, `Permissions` (catalog), `PlatformAuditLog`.
- `TenantId` source = JWT `tid` claim → `TenantResolutionMiddleware` → `ITenantContext`. Never from request body/route.
- SQL `SESSION_CONTEXT('TenantId')` set on every connection open by `TenantSessionContextInterceptor`.
- No tenant context = **fail closed** (tenant tables return zero rows, inserts rejected).

## 5. Cross-cutting conventions

- IDs: `Guid` generated in app with UUID v7 (`Guid.CreateVersion7()`).
- Timestamps: `DateTimeOffset` UTC in DB; display in `Asia/Karachi` by default (tenant setting later).
- Money (Phase 2+): `decimal(18,2)`; never float/double.
- Soft delete where needed: `IsDeleted` + named filter `"SoftDelete"`; financial records are never deleted (reversal only).
- API responses: RFC 7807 ProblemDetails for errors; paged lists `{ items, total, page, pageSize }`.
- Route shape: `/api/platform/*` (super admin), `/api/auth/*` (anonymous/any), everything else tenant-scoped `/api/*` and requires `tid`.
- Every state-changing action writes an audit entry.

## 6. Domain principles for later modules (do not violate even in Phase 1 design)

- Ownership always at **unit** level; a floor sale = one Deal covering many units.
- Ownership ≠ Possession ≠ Occupancy — separate records with their own dates.
- Active ownership shares per unit = exactly 100%.
- Money = Obligations → Receipts → Allocations; balances computed, never stored as editable values.
- Every financial event → PostingService → balanced, immutable journal entry.
