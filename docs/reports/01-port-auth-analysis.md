# Report 01 — Port Auth from Complaint Project (Step 1 analysis)

**Date:** 2026-09-29  **Prompt:** [prompts/01-port-auth.md](../prompts/01-port-auth.md) Step 1  **Status:** awaiting approval
**Source analysed:** `D:\Development\ECMS` — `ComplaintSystem.Api/` (.NET 10, EF Core 10) + `eas-complaints/` (Angular 22)
**Port inventory:** [modules/02-authentication.md §3](../modules/02-authentication.md#3-port-inventory-filled-in-by-prompt-01--step-1)

No files were modified apart from M02 §3 and this report. No complaint-domain code was copied.

---

## 1. Summary

| Area | Complaint project today | Spec (M01–M03) |
|---|---|---|
| Users | Custom `User` table + Identity's `PasswordHasher<User>` only; plain `DbContext` | `AppUser : IdentityUser<Guid>` on `IdentityUserContext<AppUser, Guid>` |
| Tenancy | None (single org; Company/Branch is business data) | Tenants, memberships, `tid`, filters, RLS |
| Roles | Global `Roles` table (int IDs, seeded names), `[Authorize(Roles=...)]` everywhere | Tenant-owned roles + permission codes + `[HasPermission]` |
| JWT | 15 min; claims `sub, email, jti, sessionId, role*` | 15 min; `sub, tid\|plt\|pre, tv, sid, name` — no roles/permissions |
| Access token transport | **httpOnly cookie** (`Path=/api`) + CSRF double-submit | **Memory** (Angular signal) + `Authorization: Bearer` |
| Refresh token | httpOnly cookie `Path=/api/v1/auth`, `SameSite=Lax/None`, 14 d, hashed, rotating, reuse → revoke session | Same idea, `SameSite=Strict`, `Path=/api/auth` |
| Revocation | Per-request session-active check (20s cache, immediate on revoke) | `TokenVersion` (`tv`) + membership cache |
| Audit | `ILogger` only; no audit table | `AuditLog` / `PlatformAuditLog`, all auth events |
| Lockout / policy | None / min length 8 | 5 fails → 15 min / min 10, 3 of 4 classes, common-password block |

**Verdict:** worth porting the session and refresh-rotation core, the token hashing, the email pipeline, the rate-limiter setup, and the Angular single-flight refresh and interceptor logic. The identity model, the roles, the cookie/CSRF transport and all authorization code need replacing.

---

## 2. Gap list — required by specs, missing in Complaint project

### M01 — Multitenancy (entirely missing)
- G1 `Tenant`, `TenantStatus`, `TenantMembership` (+ unique `(TenantId, UserId)`, filtered unique owner index)
- G2 `ITenantOwned`, `ITenantContext` / `ITenantContextSetter` (scoped, single implementation)
- G3 `TenantResolutionMiddleware` + `IMembershipCache` (2 min, invalidated on change); `membership_inactive`, `tenant_suspended`, `token_revoked` outcomes
- G4 `[RequireTenant]` filter; `PlatformAdmin` policy; tenant-token ↔ platform-route separation (T11/T12)
- G5 EF named query filter `"Tenant"` via reflection; `Guid.Empty` fail-closed
- G6 SaveChanges stamping + `TenantContextMissingException` / `CrossTenantWriteException`, `TenantId` immutability
- G7 Composite FK convention `(TenantId, XId)`
- G8 `TenantSessionContextInterceptor` + `Rls/001_tenant_policy.sql` run by migration
- G9 `AuditLog` (tenant) + `PlatformAuditLog` (global) + `IAuditLogger`
- G10 `ProvisioningService` (transactional: tenant + system roles + owner + invite + platform audit)
- G11 Platform endpoints `/api/platform/tenants*`, `/api/platform/audit`
- G12 Hangfire + `TenantJob` base (Complaint uses plain `IHostedService` reminders)
- G13 Platform-admin seed without API (exists as a hosted service for "Admin" — needs reshaping)
- G14 Two-Tenant Isolation Suite T1–T15 on real SQL Server (Complaint tests run on EF InMemory)
- G15 Angular: tenant context store, tenant switcher, platform area (tenants list/create/detail, suspend/reactivate), `platformGuard`

### M02 — Authentication
- G16 ASP.NET Core Identity (`IdentityUserContext<AppUser, Guid>`, `UserManager`, `SignInManager`)
- G17 `AppUser.IsPlatformAdmin`, `TokenVersion`, `IsActive` (exists), `LastLoginAt` (exists)
- G18 JWT variants: tenant (`tid`), platform (`plt=1`), pre-auth (`pre=1`, 5 min, valid only on `select-tenant`)
- G19 `tv` claim + check on every request and on refresh; bump on logout-all / change / reset password
- G20 Login branching: platform admin; 0 / 1 / >1 active memberships (suspended tenants excluded)
- G21 `POST /api/auth/select-tenant`, `POST /api/auth/switch-tenant`
- G22 Refresh validates membership + tenant status + `tv` (today: session + token only)
- G23 Refresh/session record carries `TenantId` (null for platform)
- G24 Identity lockout (5 attempts → 15 min)
- G25 Password policy: min 10, 3 of 4 classes, top-common-password blocklist
- G26 Rate limit per email on login (per-IP exists)
- G27 Auth audit events: `auth.login.success|failure`, `auth.logout`, `auth.refresh.reuse_detected`, `auth.password.changed|reset`, `auth.invite.accepted`, `auth.tenant.switched`
- G28 Invite model tied to tenant + existing-user path (add membership) + auto-login after accept
- G29 `/me` returning `session`, `memberships`, `permissions`, `isOwner`
- G30 Stable error codes (`invalid_credentials`, `no_active_tenant`, …) in ProblemDetails
- G31 Angular: access token in memory signal + Bearer header; `AuthStore`; `provideAppInitializer` silent restore (refresh → me); `platform.guard`; select-tenant screen; M00 auth layout with spartan/ui, light/dark

### M03 — Authorization (entirely missing)
- G32 `Permissions` catalog constants + startup sync to `Permissions` table
- G33 Tenant-owned `Role`, `RolePermission`, `UserRole`, `UserPlazaAccess` (+ RLS scripts)
- G34 System roles `Owner` (implicit all via `IsOwner`), `Admin`, `Viewer` seeded per tenant + backfill migration pattern
- G35 `HasPermissionAttribute`, `PermissionPolicyProvider`, `PermissionHandler`
- G36 `IPermissionService` (cached `perm:{tenantId}:{userId}`, 5 min, invalidated on change)
- G37 Default-deny: every tenant action has `[HasPermission]` or `[AllowAnyTenantUser]` (only a global "authenticated" fallback exists today)
- G38 Users endpoints (list, invite, roles, deactivate/reactivate, resend-invite) with §6 rules, `MaxUsers`
- G39 Roles endpoints (CRUD, system-role locks, block delete when assigned), `GET /api/permissions`, `GET /api/audit`
- G40 Audit events `user.invited`, `user.roles.changed`, `user.deactivated`, `role.created|updated|deleted`
- G41 Angular: `PermissionService`, `*hasPermission`, `permissionGuard`, permission-aware menu, users list + invite + edit roles, roles list + permission matrix, audit screen

### Cross-cutting
- G42 UUID v7 IDs (`Guid.CreateVersion7()`); Complaint uses `Guid.NewGuid()`
- G43 `DateTimeOffset` UTC; Complaint uses `DateTime` + custom JSON converters
- G44 FluentValidation; Complaint uses DataAnnotations
- G45 spartan/ui helm + semantic tokens + light/dark; Complaint uses raw Tailwind `slate-*`/`indigo-*`, no dark mode on auth screens

---

## 3. Conflict list — Complaint project vs specs

### Requested checks

| # | Check | Finding | Resolution |
|---|---|---|---|
| C2 | Identity roles (`IdentityRole` / `AspNetRoles`) | **Not used** — Identity isn't used at all. But the custom `Roles` table has the same problem: **global, unique by name, fixed int IDs seeded via `HasData`** (`Data/ComplaintDbContext.cs` ~L189–201), with `UserRole(UserId, RoleId)` untenanted. | Drop. Build M03 tenant-owned `Role`/`UserRole`/`RolePermission`. Use `IdentityUserContext` (no role tables). |
| C3 | Tokens in `localStorage` / `sessionStorage` | **Not present.** No token ever touches web storage. However, the **access token is in an httpOnly cookie** (`AuthCookieHelper`, `Path=/api`) read by `JwtBearerEvents.OnMessageReceived`, which the spec doesn't allow (spec: access token in memory; only refresh in cookie). | Modify: memory signal + Bearer header; refresh cookie only. Drop CSRF (see Q1). |
| C4 | Role-name checks | **Pervasive.** `[Authorize(Roles = RoleNames.X)]` on `AdminController`, `AdminSharedController`, `DealsController`, `DeveloperController`, `SalesPersonController`, `UserController`, `MenuController`, `SalesController`, `SettingsController`, `TablesController`, `InvitationsController`; `User.IsInRole(...)` in `TicketsController` / `AdminSharedController`; role-name comparisons in `AuthService.ImpersonateUserAsync` and `InvitationService`; **email-hard-coded grant** in `Constants/SpecialAccess.cs`. Angular: `roleGuard(ROLE_*)`, `landingRouteForRoles`, nav items filtered by `roles`, role checks in `notification-bell.ts` / `toast.ts`. | Nothing role-based is ported. Only the auth controllers are ported; they get `[AllowAnonymous]` / `[AllowAnyTenantUser]` / `[HasPermission]`. |
| C5 | Permissions in JWT | No permissions (no permission model exists), but **role names are embedded** as `ClaimTypes.Role` claims (`TokenService.cs`), which is the same anti-pattern. `email` is also in the token. | JWT = `sub`, `tid`\|`plt`\|`pre`, `tv`, `sid`, `name`. Permissions via `IPermissionService` + `/me`. |

### Other conflicts

| # | Conflict | Where | Resolution |
|---|---|---|---|
| **C1** | **Secrets committed to git**: a SQL Server `sa` password, the production JWT signing key and a Gmail SMTP app password are in tracked files. | `ComplaintSystem.Api/appsettings.Production.json`, `appsettings.Development.json` (both in `git ls-files`) | Nothing copied. **Recommend rotating all three in the ECMS project now** and purging them from history. EAS ERP uses user-secrets / Plesk config only. |
| C6 | Cross-origin deployment: CORS with credentials, `SameSite=None` in production, `environment.apiBaseUrl` rewrite, CSRF token echoed in response bodies | `Program.cs` §7, `AuthCookieHelper`, `CurrentUserDto.CsrfToken`, `environment.prod.ts`, `csrf.ts` | Drop. Single site, same origin. |
| C7 | Route prefix `/api/v1/auth` | `AuthController`, `InvitationsController`, Angular `BASE` | `/api/auth/*`. |
| C8 | Admin impersonation with no consent, hidden from the target's session list, audited only in `ILogger` | `AuthService.ImpersonateUserAsync`, `AdminController` | Drop. M01-D1 (deferred) requires owner consent, time box, `imp` claim, visible log. |
| C9 | Invite rejects an existing email with 409 "account already exists" | `InvitationService.CreateAsync/AcceptAsync` | Blocks multi-tenant membership and leaks that the email exists. Existing user → new membership. |
| C10 | Invite fixes a global role at invite time; recipient gets `User` + `BranchAdmin` automatically | `UserInvitation.RoleId`, `InvitationService.AcceptAsync` | Roles are assigned per tenant via M03 after membership. |
| C11 | Admin sets another user's password directly | `AdminController PUT staff/{id}/password` | Not in spec. Owner reset = platform `reset-access` (email + `tv` bump). |
| C12 | Password policy min 8, no complexity; no lockout | DTO `StringLength(200, MinimumLength = 8)`; `LoginAsync` | Identity options per M02 §7. |
| C13 | Login timing oracle: unknown email returns without running the hasher | `AuthService.LoginAsync` | Always run `CheckPasswordAsync` (or a dummy hash) so response time is uniform. |
| C14 | Password reset uses a custom 15-min token table; body `{ token, newPassword }` | `PasswordResetToken`, `ResetPasswordAsync` | Identity reset token; body `{ email, token, newPassword }`. |
| C15 | Profile update changes login email without verification | `PATCH /api/v1/auth/me` | Not ported (defer). |
| C16 | Errors are `{ error: "..." }`, not ProblemDetails | `ExceptionHandlingMiddleware` | ProblemDetails + `code`. |
| C17 | `CSP: default-src 'none'` on every response | `SecurityHeadersMiddleware` | Would block the Angular SPA served from `wwwroot`. Split the policy. |
| C18 | SSR packages present (`@angular/ssr`, `express`) | `package.json` | SSR not needed. |
| C19 | `DateTime` + `Guid.NewGuid()` | all entities | `DateTimeOffset` + UUID v7. |
| C20 | Auth screens use raw colors (`bg-slate-50`, `focus:ring-indigo-500`), no dark mode | `features/auth/*` | spartan/ui + semantic tokens (M00). |

---

## 4. Proposed Step 2 implementation plan

Small steps, each compiling and ending with docs updates per `.cursorrules`. Ports are marked **[port]**.

### A. Skeleton
1. Create solution + projects exactly as ARCHITECTURE §3 (Api, Core, Infrastructure, Modules, IsolationTests, ScenarioTests) and `web/` Angular workspace (standalone, zoneless-ready, no SSR). `Directory.Build.props` (nullable, warnings-as-errors for new code), `.editorconfig`, `.gitignore` (incl. `appsettings.*.local.json`, `dev-mailbox/`).
2. `Program.cs` baseline: ProblemDetails, **[port]** `ExceptionHandlingMiddleware` → ProblemDetails, **[port]** `SecurityHeadersMiddleware` (split CSP), HSTS/HTTPS in prod, SPA fallback to `wwwroot/index.html`, `/api/health`. User-secrets init. No CORS.
3. Core: `Result<T>`, `Error`, `IClock`, `Guid.CreateVersion7()` helper; `ICurrentUser`.

### B. M01 plumbing
4. `Tenant`, `TenantMembership`, `ITenantOwned`, `ITenantContext` + `ITenantContextSetter` (one scoped class).
5. `AppDbContext : IdentityUserContext<AppUser, Guid>` with `AppUser` (M02 §4). Named filter `"Tenant"` reflection loop; SaveChanges stamping/guards; composite-FK helper.
6. `TenantSessionContextInterceptor`; `Rls/001_tenant_policy.sql` executed from a migration; first migration.
7. `AuditLog`, `PlatformAuditLog`, `IAuditLogger` (+ RLS for `AuditLog`).
8. Isolation test harness on real SQL Server (LocalDB/Express 2016 SP1+), seeding Tenant A/B; first tests T1, T5, T6, T7, T13 against a dummy tenant table to prove filters + RLS early.

### C. M02 authentication
9. Identity options: password policy (+ common-password validator), lockout 5/15 min, unique email. Remove any role usage.
10. **[port]** `SecureTokenHelper`, `UserAgentParser`, `AuthOptions` (+ `PreAuthTokenLifetimeMinutes`).
11. **[port]** `AuthSession` (+ `TenantId?`) and `RefreshToken` entities/configs as global tables; `UserInvite`.
12. **[port → modify]** `TokenService` with three variants (tenant / platform / pre-auth); claims `sub, tid|plt|pre, tv, sid, name`.
13. JWT bearer config **[port]** validation params; Bearer header only; `pre=1` tokens rejected everywhere except `select-tenant` (policy); `PlatformAdmin` policy (`plt=1`).
14. `TenantResolutionMiddleware` + `IMembershipCache`, with **[port]** `SessionValidationCache` for the `sid` check and the `tv` check. `[RequireTenant]` filter. Tests T8–T12.
15. **[port → modify]** `AuthService`: login (lockout, uniform timing, platform / 0 / 1 / many), select-tenant, refresh (rotation + reuse detection + `tv` + membership + tenant status), switch-tenant, logout, logout-all (`tv` bump), `/me`.
16. **[port → modify]** `AuthCookieHelper`: refresh cookie only, `HttpOnly; Secure; SameSite=Strict; Path=/api/auth`.
17. **[port → modify]** Forgot/reset (Identity tokens, `tv` bump, uniform 200), change password (`tv` bump + reissue current).
18. **[port → modify]** Email: `IEmailSender`, `SmtpEmailSender`, `DevFileEmailSender`, templates (invite with tenant name, reset).
19. **[port → modify]** Invite validate/accept (new user sets password → login; existing user → membership after login).
20. `AuthController` at `/api/auth/*`; **[port]** rate limiter (per IP) + per-email login partition.
21. Auth audit events wired into every flow.
22. M02 tests **[port]** from `AuthServiceTests`/`InvitationServiceTests` + spec list (0/1/many, suspended excluded, reuse revokes family, `tv` bump, lockout, pre-auth rejected).

### D. M03 authorization
23. Permission catalog constants + `Permissions` table + startup sync.
24. `Role`, `RolePermission`, `UserRole`, `UserPlazaAccess` (tenant-owned, composite FKs) + RLS script 002.
25. `HasPermissionAttribute`, `PermissionPolicyProvider`, `PermissionHandler`, `IPermissionService` (cache + invalidation), `[AllowAnyTenantUser]`, default-deny convention (startup check that fails if a tenant action lacks both).
26. Users & Roles & Permissions & Audit endpoints with §6 rules, `MaxUsers`, audit events. M03 tests.

### E. M01 provisioning + platform
27. `ProvisioningService` (transactional), system-role seeding, owner invite; T15.
28. Platform endpoints (§6) incl. suspend/reactivate with cache invalidation, reset-access; T9, T10, T14 (after Hangfire).
29. Hangfire (SQL storage) + `TenantJob` base.
30. First platform-admin seed via CLI command (`dotnet run -- seed-platform-admin`), **[port → modify]** from `AdminBootstrapHostedService`, credentials from user-secrets/env only.

### F. Angular
31. M00 tokens + `ThemeService` + auth layout + app shell (spartan/ui helm into `src/app/ui`).
32. **[port → modify]** `AuthService` + new `AuthStore` (memory `accessToken` signal), `provideAppInitializer` silent restore, **[port → modify]** interceptor (Bearer, single-flight refresh, retry once), guards (auth, guest, platform, **[new]** permission).
33. Screens: login, select-tenant, forgot, reset, accept-invite; change password (**[port → modify]** templates rebuilt on spartan/ui).
34. `PermissionService`, `*hasPermission`, permission-aware sidebar.
35. Settings: users (AG Grid) + invite + edit roles; roles + permission matrix; audit log.
36. Platform: tenants list / create / detail / suspend; tenant switcher.

### G. Gate
37. Complete T1–T15 + M02/M03 test lists; DevTools check that no token is in web storage; update all module checklists and PROJECT_STATUS.

---

## 5. Open questions — need your decision before Step 2

| # | Question | Recommendation |
|---|---|---|
| Q1 | Complaint keeps the access token in an httpOnly cookie + CSRF. The spec says memory + Bearer. Confirm we follow the spec and **drop CSRF** entirely? | **Yes, follow spec.** Bearer headers are CSRF-immune. The refresh cookie is `SameSite=Strict` on the same origin. As a cheap extra, check `Origin` on `/api/auth/refresh`. |
| Q2 | Spec models the token family as `RefreshToken.FamilyId`. Complaint has a separate `AuthSession` table (device, IP, absolute 30-day cap) that *is* the family. Keep `AuthSession` (with `TenantId`) and set `sid = FamilyId = AuthSession.Id`? | **Yes.** Cleaner revocation, enables a sessions screen later. Needs an M02 §4 update. |
| Q3 | "My sessions" list + revoke one device exists in Complaint but not in the spec. Add to M02 or defer? | Defer to an M02 follow-up (tiny once Q2 is accepted). |
| Q4 | **Multi-tab refresh race.** With memory-only access tokens, every tab calls `/refresh` on load. Two tabs refreshing at once send the same cookie, so the second one looks like reuse and the spec revokes the whole family: the user is logged out everywhere. Complaint mostly avoided this because the access cookie was shared across tabs. | Frontend: serialize refresh across tabs with the Web Locks API (`navigator.locks`) + `BroadcastChannel` to share the result. Backend: a short grace window (~10 s) where a just-rotated token returns 401 `refresh_race` without revoking the family. Needs a spec note in M02 §5. |
| Q5 | Keep the per-request `sid` (session-active) check in addition to `tv`? Without it, a single-device logout leaves that access token valid for up to 15 min. | **Keep** (cached 20 s, immediate on revoke, as in Complaint). |
| Q6 | Invite acceptance for an **existing** user: spec lists the invite endpoints as anonymous, but "accept just activates membership after login". Accept anonymously (token proves email ownership) or require login first? | Require login: the accept page shows "Log in to join {tenant}", then an authenticated `POST /invite/accept`. |
| Q7 | Can a platform admin also be a member of a tenant (same email, global uniqueness)? Spec says platform admins have no memberships. | Disallow. Platform admins use a separate EAS email. Enforce in provisioning/invite. |
| Q8 | Profile edit (name/email) exists in Complaint, not in spec. | Defer. When added, an email change must be re-verified. |
| Q9 | Rotate the leaked ECMS secrets (C1)? Outside this repo, but urgent. | Yes, now. |

**Not done in this step (by instruction):** no code created, no checkboxes ticked, PROJECT_STATUS not updated. On approval, Step 2 begins with plan item 1 and ticks "Port analysis done (§3 filled) and approved" in M02 §10.
