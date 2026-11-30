# M01 — Multitenancy & Platform Admin

**Status:** 🟦 Spec ready  **Phase:** 1 — Foundation  **Depends on:** M02 (login issues `tid`)
**Related:** [ARCHITECTURE.md](../ARCHITECTURE.md), [02-authentication.md](02-authentication.md), [03-authorization.md](03-authorization.md)

---

## 1. Purpose

Every customer (investor / plaza owner) sold by EAS gets an isolated **bubble** (Tenant). Same app, same code, same database — but no tenant can ever read or write another tenant's data. EAS Super Admins create and manage bubbles without working inside them.

## 2. Scope

**In scope (Phase 1)**
- Tenant entity, statuses, limits, support expiry
- `ITenantContext`, tenant resolution middleware, EF named query filters, SaveChanges stamping/guards
- SQL Server RLS (filter + block predicates) via `SESSION_CONTEXT`
- Composite FK convention
- Tenant provisioning (super admin creates tenant + owner invite)
- Super-admin (Platform) area: tenant list, create, detail, suspend/reactivate, limits, reset owner access
- Tenant-aware Hangfire job base
- Audit log (tenant + platform)
- Two-Tenant Isolation Test Suite

**Deferred (design fields now, build later)**
- Impersonation with owner consent (M01-D1)
- Tenant settings UI (timezone, unit-code format, currency) (M01-D2)
- Subscription billing (`PlanCode` field only)

## 3. Data model

### 3.1 Global tables (NOT tenant-filtered)

```csharp
public enum TenantStatus { Active = 1, Suspended = 2, Closed = 3 }

public class Tenant
{
    public Guid Id { get; set; }                    // UUID v7
    public string Name { get; set; } = default!;   // "Malik Group"
    public string Code { get; set; } = default!;   // short unique slug "malik-group"
    public TenantStatus Status { get; set; }
    public int? MaxPlazas { get; set; }             // null = unlimited
    public int? MaxUnits { get; set; }
    public int? MaxUsers { get; set; }
    public DateOnly? SupportExpiresOn { get; set; } // AMC renewal reminder
    public string? PlanCode { get; set; }           // reserved for future subscriptions
    public bool AllowSupportAccess { get; set; }    // impersonation consent (deferred)
    public DateTimeOffset? SupportAccessUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }       // platform admin
    public string? SuspensionReason { get; set; }
}

public class TenantMembership
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public bool IsOwner { get; set; }               // exactly one owner per tenant (enforced)
    public bool IsActive { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    public DateTimeOffset? DeactivatedAt { get; set; }
}
// Unique index: (TenantId, UserId). Filtered unique index: (TenantId) WHERE IsOwner = 1.
```

`AppUser` (Identity) carries `IsPlatformAdmin` — see M02.

### 3.2 Tenant-owned tables (Phase 1 set)

`Roles`, `RolePermissions`, `UserRoles`, `AuditLog`, `TenantSettings` (+ every business table later).

```csharp
public interface ITenantOwned { Guid TenantId { get; set; } }
```

### 3.3 Composite FK convention

Every tenant-owned principal exposes an alternate key `(TenantId, Id)`; dependents reference it:

```csharp
builder.Entity<Role>().HasAlternateKey(r => new { r.TenantId, r.Id });
builder.Entity<UserRole>()
    .HasOne(ur => ur.Role).WithMany()
    .HasForeignKey(ur => new { ur.TenantId, ur.RoleId })
    .HasPrincipalKey(r => new { r.TenantId, r.Id });
```

## 4. Runtime plumbing

### 4.1 Tenant context

```csharp
public interface ITenantContext
{
    Guid? TenantId { get; }
    Guid? UserId { get; }
    bool IsPlatform { get; }           // super-admin request (no tid)
    Guid? ImpersonatorUserId { get; }  // deferred
    bool HasTenant => TenantId.HasValue;
}
public interface ITenantContextSetter
{
    void SetTenant(Guid tenantId, Guid userId);
    void SetPlatform(Guid userId);
}
```
Scoped service; one implementation class implements both interfaces. Hangfire jobs create a scope and call `SetTenant` first.

### 4.2 TenantResolutionMiddleware

Runs after `UseAuthentication()`, before `UseAuthorization()`.

1. Unauthenticated → do nothing (anonymous endpoints only).
2. Token has `plt=1` → `SetPlatform(userId)`; request path must start with `/api/platform` else 403.
3. Token has `tid` → load membership from `IMembershipCache` (IMemoryCache, 2 min, invalidated on change):
   - membership missing / inactive → 403 `membership_inactive`
   - tenant not Active → 403 `tenant_suspended`
   - token `tv` ≠ user's current `TokenVersion` → 401 `token_revoked`
   - else `SetTenant(tid, userId)`
4. Path under `/api/platform` with a tenant token → 403.
5. Tenant endpoints without `tid` → 403 (enforced by global `[RequireTenant]` filter on tenant controllers).

### 4.3 EF Core named query filters (EF Core 10)

```csharp
// AppDbContext.OnModelCreating
foreach (var et in modelBuilder.Model.GetEntityTypes()
             .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
{
    modelBuilder.Entity(et.ClrType)
        .HasQueryFilter("Tenant", BuildTenantFilter(et.ClrType));
}

// e => e.TenantId == this.CurrentTenantId   (CurrentTenantId = _tenant.TenantId ?? Guid.Empty)
```
- `Guid.Empty` when no tenant → zero rows (fail closed).
- `IgnoreQueryFilters(["Tenant"])` allowed **only** inside `Modules/Platform`.

### 4.4 SaveChanges guard

```csharp
foreach (var e in ChangeTracker.Entries<ITenantOwned>())
{
    if (e.State == EntityState.Added)
    {
        if (!_tenant.HasTenant) throw new TenantContextMissingException();
        if (e.Entity.TenantId != Guid.Empty && e.Entity.TenantId != _tenant.TenantId)
            throw new CrossTenantWriteException();
        e.Entity.TenantId = _tenant.TenantId!.Value;
    }
    else if (e.State == EntityState.Modified && e.Property(x => x.TenantId).IsModified)
        throw new CrossTenantWriteException();   // TenantId is immutable
}
```
(Platform provisioning uses a dedicated `ProvisioningService` that sets tenant context to the new tenant inside its transaction.)

### 4.5 SQL Server RLS (backstop)

`Infrastructure/Persistence/Rls/001_tenant_policy.sql`:
```sql
CREATE SCHEMA security;
GO
CREATE FUNCTION security.fn_tenant_access(@TenantId uniqueidentifier)
RETURNS TABLE WITH SCHEMABINDING
AS RETURN
    SELECT 1 AS allowed
    WHERE @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier)
       OR CAST(SESSION_CONTEXT(N'IsPlatform') AS bit) = 1;
GO
CREATE SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Roles,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Roles AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Roles AFTER UPDATE
    -- repeat for RolePermissions, UserRoles, AuditLog, TenantSettings, and every new tenant table
WITH (STATE = ON);
```

`TenantSessionContextInterceptor : DbConnectionInterceptor` → on `ConnectionOpened(Async)`:
```sql
EXEC sp_set_session_context @key = N'TenantId',  @value = @tid,  @read_only = 1;
EXEC sp_set_session_context @key = N'IsPlatform', @value = @plt, @read_only = 1;
```
- Tenant request → TenantId set, IsPlatform = 0. Platform → IsPlatform = 1. Anonymous → nothing set (fail closed).
- Pooled connections are reset (`sp_reset_connection`) before reuse, which clears session context — **verified by isolation test T7**.
- Every migration that adds a tenant table MUST add a matching RLS script (checklist item in PR).

### 4.6 Hangfire tenant-aware jobs

```csharp
public abstract class TenantJob
{
    // Every job signature starts with Guid tenantId
    protected async Task RunInTenant(IServiceProvider sp, Guid tenantId, Func<IServiceProvider, Task> work)
    {
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenantId, SystemUser.Id);
        await work(scope.ServiceProvider);
    }
}
```
Jobs must be idempotent. Suspended tenants: jobs skip and log.

### 4.7 Audit log

```csharp
public class AuditLog : ITenantOwned
{
    public Guid Id; public Guid TenantId; public Guid? UserId; public Guid? ImpersonatorUserId;
    public string Action;        // "user.invited", "role.updated", "auth.login.success" ...
    public string? EntityType; public Guid? EntityId;
    public string? ChangesJson;  // before/after for updates
    public string? Ip; public string? UserAgent; public DateTimeOffset At;
}
// PlatformAuditLog (global): same shape + TenantId nullable — for super-admin actions.
```

## 5. Tenant provisioning (Super Admin)

`POST /api/platform/tenants` — single DB transaction:
1. Validate unique `Code`; create `Tenant` (Active).
2. Set provisioning context to new tenant.
3. Seed system roles (`Owner`, `Admin`, `Viewer`) + their permissions (from M03 catalog).
4. Owner user: find by email → reuse, else create `AppUser` (no password, `EmailConfirmed = false`).
5. Create `TenantMembership (IsOwner = true)` + `UserRole(Owner)`.
6. Create invite token (24–72h) → email "Set your password" link (`/accept-invite?token=...`).
7. Write `PlatformAuditLog` (`tenant.created`).
8. Commit. If email sending fails → tenant still created; admin can "Resend invite".

### 5.1 First user: invite or set password (D11 — built 2026-11-30: `ownerPassword` set = password, absent = invitation)
When creating a tenant the super admin chooses how its first user gets access:
- **Send invitation** (existing behaviour): owner email → invite link, the owner sets their own password.
- **Set password now:** owner email + full name + password. The owner account and membership are created **active** in the
  same provisioning transaction, with `MustChangePassword = true` (M02 §6.7a). No email is sent.
The first user is always the tenant **Owner** (membership flag + Owner role). "Set password now" is refused when the email
already belongs to an existing login — that person must be invited instead.
`POST /api/platform/tenants` gains `ownerAccess: "Invite" | "Password"` and `ownerPassword` (required for `Password`).
The tenant form shows the two options as a choice; the password is typed twice and checked against the policy.

## 6. API endpoints (Platform)

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/platform/tenants` | Paged list: name, code, status, users/plazas/units count, support expiry |
| POST | `/api/platform/tenants` | Create tenant + owner invite |
| GET | `/api/platform/tenants/{id}` | Detail (no business data — counts only) |
| PUT | `/api/platform/tenants/{id}` | Update name, limits, support expiry |
| POST | `/api/platform/tenants/{id}/suspend` | Body: reason. Invalidates membership cache |
| POST | `/api/platform/tenants/{id}/reactivate` | |
| POST | `/api/platform/tenants/{id}/owner/resend-invite` | |
| POST | `/api/platform/tenants/{id}/owner/reset-access` | Forces password reset email + bumps TokenVersion |
| DELETE | `/api/platform/tenants/{id}` | Soft delete: `Status = Closed`, `DeletedAt`; members locked out on their next request; pending invites revoked; code freed |
| GET | `/api/platform/organizations` | Paged list: name, contact, city, tenant count (`search`) |
| POST | `/api/platform/organizations` | Create (only `name` is required — used by the tenant form dropdown) |
| GET | `/api/platform/organizations/{id}` | Detail + its tenants |
| PUT | `/api/platform/organizations/{id}` | Update |
| DELETE | `/api/platform/organizations/{id}` | Soft delete; 409 `organization_in_use` while it has live tenants |
| GET | `/api/platform/audit` | Platform audit log |

**Organizations (2026-10-01).** `Organizations` is a global table (not tenant-filtered, platform sessions only): Name (unique among live rows), LegalName, ContactName, Email, Phone, Address, City, Country, TaxNumber, Notes, CreatedAt/By, DeletedAt/By. `Tenants.OrganizationId` is required (FK, restrict); `POST/PUT /tenants` take `organizationId`; `GET /tenants` accepts `organizationId` and returns `organizationName`. Deleted tenants and organizations are excluded from every platform list and return 404 by id. Platform audit actions: `organization.created|updated|deleted`, `tenant.deleted`.

## 7. Angular (web)

- `core/tenant/tenant-context.store.ts` — signal: current tenant `{ id, name, code }`, memberships list
- `core/tenant/tenant-switcher.component.ts` — shown in top bar when user has > 1 membership
- `features/platform/` — `tenants-list`, ~~`tenant-create` (sheet/dialog)~~ `tenant-form` page (`/platform/tenants/new`, `/:id/edit`), `tenant-detail`, `organizations-list`, `organization-form` page (`/new`, `/:id/edit`), `organization-detail`; guarded by `platformGuard`
- Platform area uses the same shell with a distinct top-bar badge "EAS Platform"

## 8. Rules (non-negotiable)

1. TenantId comes only from the JWT `tid` claim. Never from body, query, route, or header.
2. Every tenant table: `ITenantOwned`, named filter `"Tenant"`, RLS script, composite FKs.
3. `IgnoreQueryFilters` only in `Modules/Platform`.
4. Dapper queries must include `WHERE TenantId = @TenantId` (RLS is backstop, not primary).
5. No tenant context → fail closed. Never default to "all tenants".
6. Platform detail screens show counts, never business records.
7. Suspension takes effect on the next request (cache invalidation), not at token expiry.

## 9. Acceptance — Two-Tenant Isolation Test Suite (Phase 1 exit gate)

Setup: Tenant A (owner a@x.com), Tenant B (owner b@x.com), a user `both@x.com` member of A and B, one platform admin.

| # | Test | Expected |
|---|---|---|
| T1 | A lists roles | Only A's roles |
| T2 | A GET B's role by id | 404 (not 403 — do not reveal existence) |
| T3 | A PUT/DELETE B's role by id | 404, no change in DB |
| T4 | A POST with body `tenantId = B` | Saved under A (body value ignored) or 400; never B |
| T5 | Dapper query without tenant WHERE (test-only) under A | RLS returns only A rows |
| T6 | Raw SQL insert with B's TenantId under A context | Blocked by RLS block predicate |
| T7 | Pooled connection reuse: request A then request B on same pool | Each sees only own rows |
| T8 | `both@x.com` token for A cannot read B until switch-tenant | Pass |
| T9 | Suspend A → A's existing valid token | Next request 403 `tenant_suspended` |
| T10 | Deactivate membership → user token | Next request 403 |
| T11 | Tenant token calling `/api/platform/*` | 403 |
| T12 | Platform token calling tenant endpoint | 403 |
| T13 | Anonymous DB access path (no context) | Zero tenant rows |
| T14 | Hangfire job for A | Touches only A rows |
| T15 | Provisioning creates roles/owner under new tenant only | Pass |

## 10. Checklist

### Backend
- [x] `Tenant`, `TenantMembership` entities + configurations + migration
- [x] `ITenantOwned`, `ITenantContext`, `ITenantContextSetter`, implementation (scoped)
- [x] `TenantResolutionMiddleware` + `IMembershipCache` with invalidation — cache = `AuthStateCache` (membership 2 min, user/tv 2 min, session 20 s; explicit invalidation)
- [x] `[RequireTenant]` global filter for tenant controllers; platform policy for `/api/platform` — `[RequireTenant]` attribute + `PlatformAdmin` policy; made global together with M03 default-deny
- [x] Named query filter `"Tenant"` applied to all `ITenantOwned` via reflection loop
- [x] SaveChanges stamping + cross-tenant guards
- [x] Composite FK convention helper + applied to Phase 1 tables — helper + (TenantId, Id) alternate keys; no tenant→tenant relationships exist yet (first use in M03)
- [x] `TenantSessionContextInterceptor`
- [x] RLS scripts (`Rls/001_tenant_policy.sql`) executed by migration — verified on the dev SQL Server 2022 Express
- [x] `AuditLog` + `PlatformAuditLog` + `IAuditLogger`
- [x] `ProvisioningService` (transactional) + invite email — single transaction; email queued after commit
- [x] Platform endpoints (§6) — + POST /api/platform/jobs-session for the Hangfire dashboard
- [x] Hangfire setup + `TenantJob` base — SQL Server storage, schema [HangFire]; emails moved onto Hangfire (payload encrypted with Data Protection)
- [x] Seed: first platform admin via CLI/seed (never via API) — `dotnet run -- seed-platform-admin` (PlatformAdmin:* from user-secrets/env)

### Frontend
- [x] Tenant context store + switcher — session/memberships live in AuthStore; switcher in the top bar
- [x] Platform: tenants list (AG Grid), create sheet, detail, suspend/reactivate dialogs — + reset-access / resend-invite, platform audit page
- [x] `platformGuard`

### Tests
- [x] Isolation suite T1–T15 green — on EASPropertyERP_Test (2026-09-29)

## 11. Definition of Done
- [x] All checklist items ticked
- [x] T1–T15 pass in CI/local — local; no CI pipeline yet
- [ ] RLS verified on the Plesk SQL Server instance (not only local) — **open**: verified on the dev SQL Server 2022 Express only; waits for B1/B2
- [x] PROJECT_STATUS.md updated

## 12. Deferred items
- **M01-D1 Impersonation:** requires `Tenant.AllowSupportAccess` + `SupportAccessUntil`; read-only by default; token carries `imp` claim; every request logged; owner sees log.
- **M01-D2 Tenant settings UI:** timezone, currency, unit code format, fiscal year.

## 13. Changelog
- 2026-09-28 — Spec created.
- 2026-10-01 — §5.1 added: first user by invite or by set password (D11). Spec only.
- 2026-10-01 — Organizations (entity, endpoints, screens, migration `Organizations` with backfill); tenant soft delete; tenant create/edit moved from a sheet to pages. Tests: organization lifecycle, platform-only access, tenant delete.
- 2026-09-29 — Plumbing, RLS 001/002, provisioning, platform endpoints, Hangfire + TenantJob, seed CLI, platform UI; T1–T15 green locally.
