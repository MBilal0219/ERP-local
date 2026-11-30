# M03 — Authorization (Roles & Permissions)

**Status:** 🟦 Spec ready  **Phase:** 1 — Foundation  **Depends on:** M01, M02

---

## 1. Purpose

Inside each bubble, the owner decides who can do what. Roles are **per tenant** (two tenants can both have "Accountant" with different permissions). Code checks **permissions**, never role names.

## 2. Concepts

| Concept | Scope | Notes |
|---|---|---|
| Permission | Global catalog (code constants) | e.g. `Users.Manage`. Synced to `Permissions` table at startup |
| Role | Tenant-owned | System roles seeded per tenant + custom roles created by owner/admin |
| UserRole | Tenant-owned | A user can hold several roles in a tenant |
| Owner | Membership flag | **Implicitly has all permissions**, including ones added in future modules |
| Plaza scope | Tenant-owned (Phase 2 ready) | `UserPlazaAccess` restricts a user to specific plazas; empty = all plazas |

## 3. Data model

```csharp
public class Permission            // global catalog
{ public string Code { get; set; } = default!;  public string Module { get; set; } = default!; public string Description { get; set; } = default!; }

public class Role : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;  public string NormalizedName { get; set; } = default!;
    public string? Description { get; set; }
    public bool IsSystem { get; set; }       // system roles: name locked, cannot delete
    public DateTimeOffset CreatedAt { get; set; }
}
// Unique: (TenantId, NormalizedName)

public class RolePermission : ITenantOwned
{ public Guid TenantId { get; set; } public Guid RoleId { get; set; } public string PermissionCode { get; set; } = default!; }
// PK: (TenantId, RoleId, PermissionCode)

public class UserRole : ITenantOwned
{ public Guid TenantId { get; set; } public Guid UserId { get; set; } public Guid RoleId { get; set; } }
// PK: (TenantId, UserId, RoleId)

public class UserPlazaAccess : ITenantOwned   // table created now, enforced from M04
{ public Guid TenantId { get; set; } public Guid UserId { get; set; } public Guid PlazaId { get; set; } }
```

## 4. Permission catalog (Phase 1)

```csharp
public static class Permissions
{
    public static class Users    { public const string View = "Users.View";   public const string Manage = "Users.Manage"; }
    public static class Roles    { public const string View = "Roles.View";   public const string Manage = "Roles.Manage"; }
    public static class Settings { public const string Manage = "Settings.Manage"; }
    public static class Audit    { public const string View = "Audit.View"; }
    // Phase 2+ modules append here: Plazas.*, Units.*, Deals.*, Receipts.Post, Journal.Post ...
}
```
Convention: `{Module}.{Action}` — actions: `View`, `Create`, `Edit`, `Delete`, `Manage`, `Post`, `Approve`, `Export`.

### System roles seeded per tenant

| Role | Permissions |
|---|---|
| Owner | (implicit all — via `IsOwner`, no rows needed) |
| Admin | All Phase 1 permissions |
| Viewer | `*.View` |

New modules add their permissions to the catalog and a migration/seed updates Admin/Viewer defaults for **all existing tenants**.

### Phase 2 additions (2026-10-01 — M04, M04b, M05)

| Code | Module | Meaning | Admin | Viewer |
|---|---|---|---|---|
| `MasterData.View` | MasterData | See floor levels, portions, categories, unit types | ✔ | ✔ |
| `MasterData.Manage` | MasterData | Create, edit, deactivate and delete master data | ✔ | |
| `Plazas.View` | Plazas | See plazas, their floors and portions | ✔ | ✔ |
| `Plazas.Manage` | Plazas | Create, edit and delete plazas; set floors and portions | ✔ | |
| `Units.View` | Units | See units and their standard price | ✔ | ✔ |
| `Units.Manage` | Units | Create, edit and delete units | ✔ | |
| `RateCards.View` | RateCards | See current rates, history and the below-standard report | ✔ | ✔ |
| `RateCards.Manage` | RateCards | Create rate cards and new versions (never edit old ones) | ✔ | |
| `Pricing.ApproveDiscount` | Pricing | Agree a price below the standard amount (with a reason) | ✔ | |
| `Parties.View` | Parties | See parties (CNIC masked) | ✔ | ✔ |
| `Parties.Manage` | Parties | Create, edit and delete parties | ✔ | |
| `Parties.ViewCnic` | Parties | See a party's full CNIC (audited) | ✔ | |

Notes: Viewer = every code whose action is exactly `View`, so `Parties.ViewCnic` and `Pricing.ApproveDiscount` are not
given to Viewer. Admin gets every code by default; an owner who wants a narrower Admin unticks them in the role editor.
`Plazas.View/Manage` already exist from the demo cut and until Stage 2 also cover units; Stage 2 splits units out into `Units.*`.
The owner always has everything.

## 5. Enforcement

### 5.1 Backend
```csharp
[HasPermission(Permissions.Users.Manage)]
[HttpPost("users/invite")]
public async Task<IActionResult> Invite(...) { ... }
```
- `HasPermissionAttribute : AuthorizeAttribute` → policy name `perm:Users.Manage`
- `PermissionPolicyProvider : IAuthorizationPolicyProvider` builds policies on the fly
- `PermissionHandler` → `IPermissionService.HasAsync(userId, tenantId, code)`
  - Owner → true
  - else union of role permissions, cached in `IMemoryCache` key `perm:{tenantId}:{userId}` (5 min)
  - Cache invalidated when user roles or role permissions change
- Platform endpoints use policy `PlatformAdmin` (claim `plt=1`), not permissions.
- **Default deny:** tenant controllers get a global filter that fails build-time review if an action lacks `[HasPermission]` or `[AllowAnyTenantUser]` (explicit opt-out for things like `/me`).

### 5.2 Frontend (UX only — server is the authority)
- `PermissionService.has(code)` reading `AuthStore.permissions` signal (from `/api/auth/me`)
- `*hasPermission="'Users.Manage'"` structural directive (hide buttons/menu items)
- `permissionGuard('Users.View')` for routes
- Menu config declares required permission per item → items filtered automatically
- After role changes, the frontend re-fetches `/me` (server returns `X-Permissions-Changed: 1` header when a user's permissions changed since token issue — optional nicety)

## 6. User management (inside a tenant)

| Action | Rule |
|---|---|
| Invite user | Email → existing global user gets new membership; new user gets invite (M02 §6.5). Enforce `Tenant.MaxUsers`. |
| Create user with password (D11 — built 2026-11-30) | `Users.Manage`. Email + name + password + roles → active membership at once, `MustChangePassword = true`, audit `user.password.set_by_admin` (M02 §6.7a). Refused if the email already has a login (invite instead). Counts toward `Tenant.MaxUsers`. `POST /api/users` · screen: "Invite" and "Create account" as two options on the add-user page |
| Assign roles | Any roles of this tenant; cannot assign to the Owner (owner doesn't need roles) |
| Deactivate user | Sets membership `IsActive = false` (never deletes the user); invalidates caches; cannot deactivate Owner or yourself |
| Transfer ownership | Owner only; target must be active member; old owner becomes Admin. (Can defer to later — keep endpoint stub) |
| Edit system role | Permissions of Admin/Viewer editable; Owner not editable; system role names locked |
| Delete role | Custom roles only; blocked if assigned to users (must reassign first) |

## 7. API

| Method | Route | Permission |
|---|---|---|
| GET | `/api/users` | Users.View |
| GET | `/api/users/{id}` | Users.View |
| DELETE | `/api/users/{id}` | Users.Manage — removes the user from this tenant (membership, roles, plaza access, pending invites); not the owner, not yourself; the login and audit rows stay; can be invited again |
| POST | `/api/users/invite` | Users.Manage |
| PUT | `/api/users/{id}/roles` | Users.Manage |
| POST | `/api/users/{id}/deactivate` · `/reactivate` | Users.Manage |
| POST | `/api/users/{id}/resend-invite` | Users.Manage |
| GET | `/api/roles` | Roles.View |
| GET | `/api/roles/{id}` | Roles.View |
| POST | `/api/roles` | Roles.Manage |
| PUT | `/api/roles/{id}` | Roles.Manage |
| DELETE | `/api/roles/{id}` | Roles.Manage |
| GET | `/api/permissions` | Roles.View (catalog grouped by module) |
| GET | `/api/audit` | Audit.View |

## 8. Angular screens

```
features/settings/
  users/        users-list (AG Grid: name, email, roles, status, last login; row actions incl. Delete) · user-invite page (/users/invite) · user-edit page (/users/:id) — sheets removed 2026-10-01
  roles/        roles-list · role-editor (permission matrix grouped by module: rows = modules, columns = actions, checkboxes)
  audit/        audit-log list (filters: user, action, date)
```

## 9. Checklist

### Backend
- [x] Entities + configs + migration (Permission, Role, RolePermission, UserRole, UserPlazaAccess) — composite FKs incl. UserRoles(TenantId,UserId) → TenantMemberships
- [x] RLS scripts for the 4 tenant tables — Rls/002_access_tables.sql
- [x] Permission catalog constants + startup sync to `Permissions` table — backfills Admin/Viewer of existing tenants with NEW codes only
- [x] System role seeding in `ProvisioningService` + migration to backfill existing tenants
- [x] `HasPermissionAttribute`, `PermissionPolicyProvider`, `PermissionHandler`
- [x] `IPermissionService` with cache + invalidation — perm:{tenant}:{user} 5 min + per-tenant change token
- [x] Default-deny convention for tenant controllers — EndpointSecurityValidator: app refuses to start
- [x] Users & Roles endpoints (§7) with rules (§6) — transfer ownership deferred (no stub endpoint)
- [x] Audit events: `user.invited`, `user.roles.changed`, `user.deactivated`, `role.created|updated|deleted` — + user.reactivated, user.invite.resent

### Frontend
- [x] PermissionService, `*hasPermission`, `permissionGuard`
- [x] Permission-aware sidebar menu
- [x] Users list + invite + edit roles
- [x] Roles list + permission matrix editor
- [x] Audit log screen — filters: user, action, date; server paging

### Tests
- [x] User without `Users.Manage` → 403 on invite
- [x] Owner passes every permission check including a newly added code
- [x] Role permission change reflected within one request after cache invalidation
- [x] Same role name in Tenant A and B with different permissions → independent
- [x] Cannot delete assigned role / system role; cannot deactivate owner
- [x] MaxUsers limit enforced

## 10. Definition of Done
- [x] Checklist complete, tests green
- [x] Every tenant endpoint has explicit permission or explicit opt-out — enforced at startup by EndpointSecurityValidator
- [x] PROJECT_STATUS.md updated

## 11. Changelog
- 2026-09-28 — Spec created.
- 2026-10-01 — Phase 2 permission codes listed (§4); "create user with password" rule added (§6, D11). Spec only.
- 2026-10-01 — User GET/DELETE (remove from tenant, audit `user.removed`); invite and edit-roles moved from sheets to pages; roles list got row actions (Edit, Delete).
- 2026-09-29 — Implemented: catalog + sync/backfill, tenant roles, HasPermission + dynamic policies + cached IPermissionService, default-deny startup check, users/roles/permissions/audit endpoints + screens. Transfer ownership deferred.
