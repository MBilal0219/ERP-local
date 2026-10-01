# Prompt 01 — Port Auth from Complaint Project & Integrate (Phase 1)

> Paste the block below into Cursor (Agent mode). Replace `{{COMPLAINT_PROJECT_PATH}}` with the real path.
> Run **Step 1 alone first**, review the report, then run Step 2.

---

## STEP 1 — Analysis only (no code changes)

```
You are working on EAS Property ERP. Before anything else, read:
- docs/PROJECT_STATUS.md
- docs/ARCHITECTURE.md
- docs/modules/01-multitenancy.md
- docs/modules/02-authentication.md
- docs/modules/03-authorization.md
- .cursorrules

Then analyze the authentication & authorization implementation in the Complaint Management project at:
"D:\Development\ECMS"

Scope of analysis (backend + Angular):
- User entity, Identity setup (IdentityDbContext vs custom), roles/permissions model
- JWT issuing, claims, signing config, expiry
- Refresh tokens: storage, rotation, revocation
- Login / logout / forgot / reset / change password / invite flows
- Authorization: [Authorize(Roles=...)], policies, permission checks
- Audit logging of auth events
- Angular: auth service, token storage, interceptor, refresh handling, guards, permission directive, login screens

DO NOT modify any file. DO NOT copy complaint-domain code (complaints, tickets, departments, etc.).

Produce:
1. Fill the "Port inventory" table in docs/modules/02-authentication.md §3 with one row per piece:
   file(s) | Keep / Modify / Drop | reason.
2. A gap list: everything the specs (M01, M02, M03) require that the Complaint project does not have.
3. A conflict list: anything in the Complaint project that violates the specs, especially:
   - Identity roles (IdentityRole / AspNetRoles) — spec requires custom tenant-owned roles
   - tokens stored in localStorage/sessionStorage — spec requires memory + httpOnly cookie
   - role-name checks — spec requires permission-based policies
   - permissions embedded in JWT — spec says resolve server-side
4. A proposed step-by-step implementation plan (ordered, small steps) for Step 2.

Stop after writing the report. Wait for my approval.
```

---

## STEP 2 — Implement (after approving Step 1)

```
Approved. Implement Phase 1 foundation following the plan from Step 1 and the specs.
Work in this order and keep each step compiling:

1. Solution skeleton exactly as docs/ARCHITECTURE.md §3 (backend projects + Angular workspace in /frontend, backend in /api).
2. M01 core plumbing: Tenant, TenantMembership, ITenantOwned, ITenantContext(+Setter),
   TenantResolutionMiddleware, named query filter "Tenant", SaveChanges guards,
   TenantSessionContextInterceptor, RLS script 001, AuditLog + PlatformAuditLog.
3. M02 auth ported from the Complaint project, modified per the Step 1 report:
   AppUser on IdentityUserContext<AppUser, Guid>, JWT variants (tenant/platform/pre-auth),
   rotating refresh tokens in httpOnly cookie, all flows in M02 §6, rate limiting, auth audit events.
4. M03 authorization: permission catalog, custom Roles/RolePermissions/UserRoles/UserPlazaAccess,
   HasPermission attribute + dynamic policy provider + handler + cached IPermissionService,
   default-deny convention, users & roles endpoints.
5. M01 provisioning + platform endpoints + first platform-admin seed (CLI/seed, never API).
6. Angular: M00 theme tokens + ThemeService + shell layouts, then auth screens/services/interceptor/guards,
   then settings (users, roles, audit), then platform (tenants). Use spartan/ui helm components and
   semantic tokens only (teal theme, light/dark).
7. tests/EAS.PropertyERP.IsolationTests: implement T1–T15 from M01 §9 + M02/M03 test lists.

Rules:
- Follow .cursorrules strictly.
- After EACH numbered step: tick checkboxes in the relevant module md, update docs/PROJECT_STATUS.md
  (module status + Decisions log if anything was decided), and summarize what changed.
- If a spec is ambiguous or conflicts with the Complaint code, stop and ask — do not guess.
- Never store the JWT signing key, connection strings or SMTP passwords in the repo (use user-secrets locally,
  server config on Plesk).
```
