# M02 — Authentication

**Status:** 🟦 Spec ready  **Phase:** 1 — Foundation
**Source:** Port from the Complaint Management project (see [prompts/01-port-auth.md](../prompts/01-port-auth.md))
**Related:** [01-multitenancy.md](01-multitenancy.md), [03-authorization.md](03-authorization.md)

---

## 1. Purpose

Prove who the user is, and **which bubble they are working in**. Reuse the proven auth from the Complaint project, then make it tenant-aware.

## 2. Scope

**In scope:** login, tenant selection/switching, JWT access tokens, rotating refresh tokens, logout (single + all devices), `/me`, invite acceptance (set password), forgot/reset password, change password, lockout, rate limiting, platform admin login, Angular auth flows.

**Out of scope (later):** 2FA/OTP (keep hooks if the Complaint project has it), SSO/OAuth, buyer/renter self-service portal logins.

## 3. Port inventory (filled in by prompt 01 — Step 1)

Source analysed: `D:\Development\ECMS` — backend `ComplaintSystem.Api/` (paths below relative to it), Angular `eas-complaints/src/app/` (prefixed `web:`). The `ComplaintSystem.Api - Copy/` folder is an older duplicate and was ignored.
Full analysis (gaps, conflicts, Step 2 plan, open questions): [reports/01-port-auth-analysis.md](../reports/01-port-auth-analysis.md).

**Headline:** the Complaint project does **not** use ASP.NET Identity (custom `User` + Identity's `PasswordHasher<User>` only), has **no tenancy**, uses **global role names** everywhere, and keeps the **access token in an httpOnly cookie + CSRF double-submit** (not memory + Bearer). The session/refresh-rotation core and email plumbing are solid and worth porting.

#### Backend

| Piece in Complaint project | File(s) | Decision (Keep / Modify / Drop) | Notes |
|---|---|---|---|
| User entity | `Entities/User.cs` | **Modify** | Becomes `AppUser : IdentityUser<Guid>` (M02 §4). Drop `CompanyId`, `BranchId`, `Location`, `CanSelfFileComplaints`, `EmployeeProfile`, `RowVersion` (Identity has `ConcurrencyStamp`). Rename `DisplayName`→`FullName`. Add `IsPlatformAdmin`, `TokenVersion`. `DateTime`→`DateTimeOffset`. |
| DbContext base | `Data/ComplaintDbContext.cs` (auth sections, lines ~76–350) | **Modify** | Plain `DbContext` today → `IdentityUserContext<AppUser, Guid>`. Port only the `AuthSession`, `RefreshToken`, invite configs into `Infrastructure/Persistence/Configurations/`. Everything else is complaint-domain → ignore. |
| Password hashing | `IPasswordHasher<User>` registration in `Program.cs` | **Modify** | Replaced by `UserManager`/`SignInManager` (same Identity V3 hash format). |
| Role / UserRole (global, `int` IDs, `HasData` seed) | `Entities/Role.cs`, `Entities/UserRole.cs`, `Repositories/RoleRepository.cs` | **Drop** | Global, name-unique roles. Replaced by M03 tenant-owned `Role` / `UserRole` / `RolePermission`. |
| Role-name constants | `Constants/RoleNames.cs` | **Drop** | Violates "check permissions, never role names". |
| Hard-coded email access grant | `Constants/SpecialAccess.cs` | **Drop** | Email-based authorization stopgap; M03 permissions replace it. |
| Session (token family) | `Entities/AuthSession.cs`, `Repositories/AuthSessionRepository.cs` | **Modify** | Keep as the refresh "family" (`FamilyId` = `AuthSession.Id`, JWT `sid`). Add `TenantId?` (null = platform). Drop `ImpersonatedByUserId` (M01-D1 deferred). Needs spec sign-off: see report §5 Q2. |
| Refresh token | `Entities/RefreshToken.cs`, `Repositories/RefreshTokenRepository.cs` | **Modify** | SHA-256 hash, `UsedAtUtc`, `ReplacedByTokenId`, `ReuseDetectedAtUtc` all match the spec. Add `CreatedByIp`/`UserAgent` or keep them on the session. `DateTimeOffset`, UUID v7. |
| Rotation + reuse detection | `Services/AuthService.cs` → `RefreshAsync`, `HandleReuseDetectedAsync`, `IssueRefreshToken` | **Keep** (logic) | Reuse revokes the whole session. Add `TokenVersion`, membership and tenant-status checks (M02 §6.2) plus the `auth.refresh.reuse_detected` audit event. |
| Login | `AuthService.LoginAsync` | **Modify** | Add Identity lockout, `IsPlatformAdmin` branch, 0/1/many membership branching, pre-auth token, audit. Also fix the timing oracle: no hash check runs when the email is unknown. |
| Logout / logout-all | `AuthService.LogoutAsync/LogoutAllAsync`, `RevokeSession` | **Modify** | Keep the revoke-session and cache-mark logic. Logout-all must also bump `TokenVersion`. |
| Forgot / reset password | `AuthService.ForgotPasswordAsync/ResetPasswordAsync`, `Entities/PasswordResetToken.cs`, `Repositories/PasswordResetTokenRepository.cs` | **Modify** / **Drop** entity | Keep the uniform-response and revoke-all-sessions behaviour. Swap the custom token table for Identity's `GeneratePasswordResetTokenAsync` (spec §6.6 body is `{ email, token, newPassword }`). Bump `TokenVersion`. |
| Change password | `AuthService.ChangePasswordAsync` | **Modify** | Via `UserManager.ChangePasswordAsync`. Bump `TokenVersion` and reissue tokens for the current device (today it revokes the other sessions instead; same effect). |
| Me | `AuthService.GetCurrentUserAsync`, `DTOs/Auth/CurrentUserDto.cs` | **Modify** | New shape per M02 §6.8 (`user`, `session`, `memberships`, `permissions`, `isOwner`). Drop `Roles` and `CsrfToken`. |
| Profile edit (`PATCH /me`) | `AuthService.UpdateProfileAsync` | **Drop** (defer) | Not in spec. It changes the login email with no re-verification. |
| Sessions list / revoke one device | `AuthService.GetSessionsAsync/RevokeSessionAsync`, `DTOs/Auth/SessionDto.cs` | **Drop** (defer) | Useful but not in spec. Proposed as an M02 addition: report §5 Q3. |
| Admin impersonation | `AuthService.ImpersonateUserAsync`, `AdminController` `POST users/{id}/impersonate` | **Drop** | No consent, hidden from the target, audited only in `ILogger`. Conflicts with M01-D1 (owner consent + visible audit + `imp` claim). |
| Admin sets staff password / user status | `AdminController` `PUT staff/{id}/password`, `PATCH users/{id}/status` (`AdminService`) | **Drop** | Complaint-domain admin screens. Replaced by M03 deactivate/reactivate and M01 platform `reset-access` (email only; nobody sets another user's password). |
| JWT issuing | `Services/TokenService.cs`, `Services/Interfaces/ITokenService.cs` | **Modify** | Keep HMAC-SHA256, issuer/audience, lifetime. Claims today: `sub`, `email`, `jti`, `sessionId`, **role claims**. New claims: `sub`, `tid` \| `plt=1` \| `pre=1`, `tv`, `sid`, `name`. No roles, no permissions. |
| Auth options | `Configurations/AuthOptions.cs` | **Keep** | Add `PreAuthTokenLifetimeMinutes = 5`. `SessionAbsoluteLifetimeDays` (30) caps the rotation chain; keep it. |
| JWT bearer setup | `Program.cs` §5 (`AddJwtBearer`, `OnMessageReceived`, `OnTokenValidated`) | **Modify** | Keep validation params (30s skew; refuse to start without key outside Development). **Drop `OnMessageReceived`** (token read from cookie); use the standard `Authorization: Bearer` header. Move the session-active check into `TenantResolutionMiddleware` next to the `tv` / membership checks. |
| Session revocation cache | `Services/SessionValidationCache.cs`, `Services/Interfaces/ISessionValidationCache.cs` | **Modify** | Good pattern (immediate revoke, 20s positive TTL). Fold into `IMembershipCache` or keep alongside it, keyed by `sid`. |
| Cookie helper | `Common/AuthCookieHelper.cs` | **Modify** | Refresh cookie only: `HttpOnly`, `Secure`, **`SameSite=Strict`**, **`Path=/api/auth`**. Drop the access-token cookie, the CSRF cookie, and the `SameSite=None` production branch. |
| CSRF double-submit | `Middleware/ValidateCsrfTokenAttribute.cs` | **Drop** | Access token moves to a Bearer header (CSRF-immune), and the refresh cookie is SameSite=Strict on the same origin. Confirm: report §5 Q1. |
| Opaque token helper | `Common/SecureTokenHelper.cs` | **Keep** | Random URL-safe token + SHA-256 hash. Use 64 bytes for refresh (spec §5). |
| UA parser | `Common/UserAgentParser.cs` | **Keep** | Session display only. |
| Claims helpers | `Extensions/ClaimsPrincipalExtensions.cs` | **Modify** | Becomes `ICurrentUser` in `Core/Security` (`UserId`, `SessionId`, `TenantId`, `IsPlatform`). |
| Invitation entity | `Entities/UserInvitation.cs`, `Repositories/UserInvitationRepository.cs` | **Modify** | Becomes `UserInvite { TenantId, UserId, TokenHash, ExpiresAt, AcceptedAt, InvitedByUserId }`. Drop `RoleId`, `Location`, `Branch`, `PhoneNumber`, `CompanyId`, `BranchId`, `LeadId`, `CanSelfFileComplaints`. |
| Invitation service | `Services/InvitationService.cs`, `Services/Interfaces/IInvitationService.cs` | **Modify** | Keep the hash/validate/expire/resend/revoke skeleton. Strip all Company/Branch/Lead/POS logic. Existing email → add a membership instead of returning 409 (the 409 also leaks that the email exists). Accept → set password (new user) and log in. |
| Invitation endpoints | `Controllers/InvitationsController.cs` | **Modify** | Public part → `GET /api/auth/invite/{token}`, `POST /api/auth/invite/accept`. Admin part → M03 `POST /api/users/invite`, `/{id}/resend-invite` with `[HasPermission(Users.Manage)]`. |
| Auth controller | `Controllers/AuthController.cs` | **Modify** | Route `api/v1/auth` → `api/auth`. Add `select-tenant`, `switch-tenant`. Remove `[ValidateCsrfToken]`. Keep `[EnableRateLimiting]` on anonymous endpoints. |
| Rate limiting | `Program.cs` §6 (`auth-strict`, 10/min per IP) | **Modify** | Keep. Add a per-email partition on `login` (spec §7) and apply it to all of `/api/auth/*`. |
| Global authenticated fallback | `Program.cs` `FallbackPolicy = RequireAuthenticatedUser` | **Keep** | Baseline under M03 default-deny. |
| First admin seed | `Services/AdminBootstrapHostedService.cs`, `Configurations/BootstrapOptions.cs` | **Modify** | Seeds the first **platform admin** (`IsPlatformAdmin = true`, no tenant) from env/user-secrets. Drop the Admin-role and Company/Branch logic. Better as a CLI command than a hosted service (spec: "CLI/seed, never API"). |
| Email sender | `Services/Interfaces/IEmailSender.cs`, `Services/SmtpEmailSender.cs` (MailKit), `Services/DevFileEmailSender.cs` | **Keep** / **Modify** | Change the invite signature to `(email, fullName, tenantName, rawToken)`. Links: `/accept-invite?token=` and `/reset-password?email=&token=`. The dev-mailbox fallback is handy locally. |
| Email templates | `Services/Email/EmailTemplates.cs`, `EmailLayout.cs`, `EmailTemplateRenderer.cs` | **Modify** | Keep the renderer and HTML-encoding. Reword for EAS Property ERP (tenant name, no role), teal brand, expiry texts (invite 72h, reset per Identity token lifespan). |
| Branding by hostname | `Configurations/Branding.cs` | **Drop** | Complaint-specific. |
| SMTP / frontend options | `Configurations/SmtpOptions.cs`, `Configurations/FrontendOptions.cs` | **Keep** | Values from user-secrets / Plesk config only. `FrontendOptions.BaseUrl` = the single site origin. |
| Error handling | `Middleware/ExceptionHandlingMiddleware.cs`, `Exceptions/AppException.cs` | **Modify** | Keep the safe-message and no-stack-trace approach. Output **RFC 7807 ProblemDetails** with a stable `code` (`invalid_credentials`, `token_revoked`, …) instead of `{ error }`. |
| Security headers | `Middleware/SecurityHeadersMiddleware.cs` | **Modify** | `CSP default-src 'none'` would break the Angular app served from `wwwroot`. Use a same-origin CSP for the SPA, strict only for `/api`. Add HSTS in production. |
| CORS | `Program.cs` §7 | **Drop** | Single site, same origin (Decisions log 2026-09-28). |
| SignalR cookie auth | `Program.cs` §7b, `Realtime/*` | **Drop** | Out of scope. If added later, needs `access_token` in the query string, since tokens will be in memory. |
| UTC DateTime converters | `Serialization/UtcDateTimeJsonConverters.cs` | **Drop** | `DateTimeOffset` everywhere. |
| Committed secrets | `appsettings.Production.json`, `appsettings.Development.json` (git-tracked) | **Drop — do not copy** | These contain a real DB `sa` password, JWT signing key and SMTP app password. **Rotate them in the ECMS project** (report §3 C1). |
| Tests | `ComplaintSystem.Api.Tests/AuthServiceTests.cs` (29), `AuthEndpointsIntegrationTests.cs` (10), `InvitationServiceTests.cs` (16), `TokenServiceTests.cs`, `SecureTokenHelperTests.cs`, `TestSupport/*` | **Modify** | Good scenario list to port: rotation, reuse, revoke, reset single-use. EF InMemory can't exercise filters/RLS, so isolation tests need real SQL Server. |

#### Angular (`web:` = `eas-complaints/src/app/`)

| Piece in Complaint project | File(s) | Decision (Keep / Modify / Drop) | Notes |
|---|---|---|---|
| Auth service | `web:core/auth/auth.service.ts` | **Modify** | Keep: signals, `ensureLoaded` single-flight, `refresh()` single-flight via `share()`, `clearLocalState`. Add: `accessToken = signal<string\|null>`, `selectTenant`, `switchTenant`, new `/me` model. Split into `AuthService` + `AuthStore` (spec §8). |
| CSRF reader | `web:core/auth/csrf.ts` | **Drop** | No CSRF with Bearer header. |
| Models + role constants | `web:core/auth/models.ts` | **Modify** | Drop `ROLE_*`. New `MeResponse`, `LoginResponse` (`requiresTenantSelection`, `tenants`, `preAuthToken`). |
| Role landing | `web:core/auth/role-landing.ts`, `web:core/guards/role-landing-redirect.guard.ts` | **Drop** | Landing = tenant dashboard or platform area by `session.type`. |
| Interceptor | `web:core/interceptors/auth.interceptor.ts` | **Modify** | Keep: 401 → shared refresh → retry once, skip for login/refresh, and the "only redirect if we thought we were logged in" rule. Change: attach `Authorization: Bearer`, drop the CSRF header and `apiBaseUrl` rewriting. `withCredentials` only for `/api/auth/*`. |
| Auth / guest guards | `web:core/guards/auth.guard.ts`, `guest.guard.ts` | **Keep** / **Modify** | Guest redirect target changes (no role landing). |
| Role guard | `web:core/guards/role.guard.ts` | **Drop** | Replaced by `permissionGuard(code)` + `platformGuard`. |
| App config | `web:app.config.ts` | **Modify** | Add `provideAppInitializer` (silent `refresh → me`). No SSR. |
| SSR + cross-origin env | `package.json` (`@angular/ssr`, `express`), `web:../environments/*.ts` (`apiBaseUrl`) | **Drop** | SSR not needed (Decisions log). Same origin → no `apiBaseUrl`. |
| Dev proxy | `eas-complaints/proxy.conf.json` | **Keep** | `/api` → local API port. |
| Login screen | `web:features/auth/login/login.ts` | **Modify** | Keep the form logic. Template rewritten with spartan/ui helm + semantic tokens + M00 auth layout (currently raw `slate-*`/`indigo-*`). Add the tenant-selection branch. |
| Forgot / reset password screens | `web:features/auth/forgot-password/`, `reset-password/` | **Modify** | Same restyle. Reset reads `email` + `token` from the query string. |
| Accept invitation screen | `web:features/auth/accept-invitation/` | **Modify** | Route `/accept-invite?token=`. Shows tenant name; asks for `fullName` + password (new user) or "log in to accept" (existing user). Remove role/party fields. |
| Password input | `web:shared/ui/password-input/password-input.ts` | **Modify** | Rebuild on spartan input and keep the show/hide toggle. Add a strength hint matching the §7 policy. |
| Change password (in profile) | `web:features/profile/profile.ts` (password tab only) | **Modify** | Port the change-password form only; the profile-edit part is deferred. |
| Sessions screen | `web:features/auth/sessions/sessions.ts` | **Drop** (defer) | Follows the backend sessions endpoints decision (Q3). |
| Admin invitations | `web:core/admin/invitations.service.ts`, `invitation.models.ts`, `web:features/admin/pending-invitations/` | **Drop** | Replaced by M03 Users → invite sheet. |
| Role-filtered nav | `web:layout/sidebar-layout/nav-item.ts` (`roles?: string[]`), `sidebar-layout.ts` | **Modify** | `roles` → `permission?: string`, filtered via `PermissionService`. Session polling (`checkSessionStillValid`) is optional; keep it if cheap. |
| Permission directive | — | **Gap** | Does not exist. Build `*hasPermission` + `PermissionService` (M03 §5.2). |
| Token storage | whole app | **OK** | No token is ever put in `localStorage`/`sessionStorage`. `localStorage` is only used for sales-call form drafts (domain code, not ported). |

## 4. Data model

```csharp
// Identity: users only — NO IdentityRole
public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = default!;
    public bool IsPlatformAdmin { get; set; }       // EAS super admin
    public int TokenVersion { get; set; }           // bump → all tokens revoked
    public bool IsActive { get; set; } = true;      // global disable
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
}

// DbContext base: IdentityUserContext<AppUser, Guid>   (no roles tables from Identity)

// A login on one device for one tenant (or the platform). Its Id IS the refresh-token
// family id and the JWT `sid` claim (decision Q2, 2026-09-29).
public class AuthSession                            // global table
{
    public Guid Id { get; set; }                    // = FamilyId = JWT sid
    public Guid UserId { get; set; }
    public Guid? TenantId { get; set; }             // null for platform sessions
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }   // absolute cap (30 days) regardless of rotation
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }   // logout, logout_all, reuse_detected, tenant_switched, password_changed ...
    public string? CreatedByIp { get; set; }
    public string? UserAgent { get; set; }
    public string? DeviceType { get; set; }  public string? Platform { get; set; }  public string? Browser { get; set; }
}

public class RefreshToken                           // global table
{
    public Guid Id { get; set; }
    public Guid AuthSessionId { get; set; }         // the family
    public string TokenHash { get; set; } = default!;  // SHA-256, never store raw
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }   // min(14 days, session.ExpiresAt)
    public DateTimeOffset? UsedAt { get; set; }     // set when rotated
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
    public DateTimeOffset? ReuseDetectedAt { get; set; }
}

public class UserInvite                             // global table
{
    public Guid Id; public Guid TenantId; public Guid UserId; public string TokenHash;
    public DateTimeOffset CreatedAt; public DateTimeOffset ExpiresAt;    // 72h
    public DateTimeOffset? AcceptedAt; public DateTimeOffset? RevokedAt; public Guid InvitedByUserId;
}
```

Email uniqueness: **global** (one person = one login, many memberships).
Platform admins (`IsPlatformAdmin = true`) **never hold tenant memberships**; they use a separate EAS email. Invite/provisioning reject a platform-admin email (decision Q7).

## 5. Tokens

| Token | Lifetime | Storage (client) | Contents |
|---|---|---|---|
| Access (JWT) | 15 min | **Memory only** (Angular signal), sent as `Authorization: Bearer` | `sub`, `tid` (tenant sessions) or `plt=1` (platform), `tv`, `sid` (= `AuthSession.Id`), `name` |
| Refresh | 14 days, rotating (session capped at 30 days) | **httpOnly, Secure, SameSite=Strict cookie**, `Path=/api/auth` | opaque random 64 bytes |
| Pre-auth (tenant selection) | 5 min | memory | `sub`, `pre=1`, `tv` — only valid for `/api/auth/select-tenant` |

- Permissions are **not** in the JWT (see M03).
- **No CSRF tokens** (decision Q1): the access token travels only in the `Authorization` header (CSRF-immune); the refresh cookie is `SameSite=Strict` on the same origin. Cookie-authenticated endpoints (`/refresh`) additionally reject a request whose `Origin` header is present and differs from the site origin.
- Refresh rotation: each refresh marks the old token used and issues a new one in the same `AuthSession`. **Reuse of an already-used token → revoke the whole session** (theft detection) + audit `auth.refresh.reuse_detected`.
- **Refresh race grace window (decision Q4):** if the reused token was rotated **≤ 10 s ago**, it is treated as a benign multi-tab race: respond `401` with code `refresh_race` and **do not** revoke the session. Frontend: refreshes are serialized across tabs with the Web Locks API (`navigator.locks`, lock `eas-auth-refresh`); on `refresh_race` the client waits ~500 ms and retries refresh **once** (the cookie now holds the newer token).
- **Per-request session check (decision Q5):** every authenticated request checks that `sid` is still active (not revoked/expired) via `ISessionCache` (positive result cached 20 s; revocation marks the cache immediately), in addition to the `tv` and membership checks. A single-device logout therefore takes effect on the next request.
- Signing: HMAC-SHA256 key from server config (not in repo), ≥ 256-bit (app refuses to start otherwise). Validate issuer, audience, lifetime; clock skew 30s.

## 6. Flows

### 6.1 Login
```
POST /api/auth/login { email, password }
  → user exists, IsActive, not locked, password OK (Identity SignInManager/UserManager.CheckPasswordAsync)
  → IsPlatformAdmin?  → issue platform tokens (plt=1)  [platform admins never have memberships — Q7]
  → load ACTIVE memberships where tenant Status = Active
       0 → 403 no_active_tenant
       1 → issue tenant tokens (tid)
      >1 → 200 { requiresTenantSelection: true, tenants: [{id,name}], preAuthToken }
POST /api/auth/select-tenant { tenantId }  (Bearer preAuthToken)
  → membership check → issue tenant tokens
```
Failed attempts: Identity lockout (5 attempts → 15 min). Generic error message `invalid_credentials` (never reveal whether email exists). Unknown email still runs a password hash so response time is uniform. Audit success + failure.
Every token issue creates an `AuthSession` (+ first `RefreshToken`) and sets the refresh cookie.

### 6.2 Refresh
`POST /api/auth/refresh` (cookie) → Origin check → validate hash, not expired, not revoked, session active, user active, `TokenVersion` unchanged, membership still active + tenant Active (tenant sessions) → rotate → new access token.
Reused token: rotated ≤ 10 s ago → `401 refresh_race` (session kept); otherwise revoke session → `401 token_reused`.

### 6.3 Switch tenant
`POST /api/auth/switch-tenant { tenantId }` (Bearer) → membership check → revoke current session (`tenant_switched`) → new session + tokens for target tenant.

### 6.4 Logout
- `POST /api/auth/logout` → revoke current session (`sid`), clear cookie.
- `POST /api/auth/logout-all` → bump `TokenVersion`, revoke all user's sessions, clear cookie.

### 6.5 Invite acceptance (new users, tenant owners)
At invite time the membership is created with `IsActive = false`; a new person gets an `AppUser` with no password and `EmailConfirmed = false`.

`GET /api/auth/invite/{token}` → validate → `{ email, tenantName, existingUser }` (invalid/expired/used → `404 invite_invalid`).

**New user** (`existingUser = false`):
`POST /api/auth/invite/accept { token, fullName, password }` → set name + password, `EmailConfirmed = true`, activate membership, log in to that tenant.

**Existing user** (`existingUser = true`, already has a password — decision Q6: must log in first):
the page shows "Log in to join {tenant}" with the email prefilled. `POST /api/auth/invite/accept-existing { token, password }` → the password is verified exactly like login (lockout, uniform errors, audit) for the invited user → activate membership → log in to that tenant. This single call is the login, so it also works for a user whose only membership is the pending one.

### 6.5a My sessions (built 2026-11-28) and deferred items (decisions Q3, Q8)
- [x] "My sessions" (`feature/account-sessions`, pattern from nexa-bee SES-4/5/6): `GET /api/auth/sessions` lists the caller's active sessions (device kind, browser, OS parsed from the stored user agent at read time, IP, local-network flag, organization or "EAS Platform", signed-in and last-active times), current first; `DELETE /api/auth/sessions/{id}` signs one OTHER device out (404 for the current one or anyone else's); `POST /api/auth/sessions/revoke-others` keeps only the current one. Audited as `auth.session.revoked` / `auth.sessions.revoked_others`. Revocation is immediate (per-request `sid` check) and announced on the live hub (`sessions.changed` to `user:{id}`), so the signed-out device leaves at once. UI: My account → Sessions (`/app/account/sessions`, `/platform/account/sessions`), opened from the user menu. Approximate city/country (nexa-bee uses a local GeoLite2 file) not built.
- Profile edit (name/email). An email change must be re-verified by email before it takes effect.

### 6.6 Forgot / reset password
`POST /api/auth/forgot-password { email }` → always 200; if user exists, send Identity reset token link.
`POST /api/auth/reset-password { email, token, newPassword }` → reset + bump `TokenVersion`.

### 6.7 Change password
`POST /api/auth/change-password { currentPassword, newPassword }` → bump `TokenVersion` (other devices logged out), reissue tokens for current device.

### 6.7a Admin-set password and forced change (D11, 2026-10-01 — spec, not built)
A password may be typed for a user by someone else in two places: the super admin for a tenant's first user (M01 §5.1) and
a tenant user with `Users.Manage` when creating an account directly (M03 §6). Rules:
- The typed password goes through the normal password policy (§7). It is never emailed, logged or put in audit data.
- The account is created with `AppUser.MustChangePassword = true`; audit `user.password.set_by_admin` (who set it, for whom).
- Only for a **new** login. If the email already belongs to an existing user, setting a password is refused
  (`password_set_not_allowed`) — an existing person's password is never overwritten; use an invitation instead.
- **Login with `MustChangePassword`:** credentials are checked as usual, but no session starts. The response is
  `{ requiresPasswordChange: true, changeToken, expiresAt }` — a short-lived (10 min) token of variant `pwc` that is accepted
  by exactly one endpoint, `POST /api/auth/password/first-change { newPassword }`.
- First change: new password must pass the policy and differ from the admin-set one → clears the flag, bumps
  `TokenVersion`, audits `auth.password.changed`, then continues as a normal login (tokens, or tenant selection).
- Until the change is done the user has no access token, so no other endpoint can be reached.
- Angular: `/change-password-required` page in the auth layout (spartan sign-in block pattern, `set-password-form`), reached
  from the login page when `requiresPasswordChange` is returned; `changeToken` is kept in memory only.

### 6.8 Me
`GET /api/auth/me` →
```json
{
  "user": { "id": "...", "fullName": "...", "email": "..." },
  "session": { "type": "tenant", "tenant": { "id": "...", "name": "Malik Group" } },
  "memberships": [{ "tenantId": "...", "name": "..." }],
  "permissions": ["Users.View", "Roles.Manage"],
  "isOwner": true
}
```
Until M03 is built, `permissions` is always `[]`; `isOwner` comes from the membership. Platform sessions: `session.type = "platform"`, `tenant = null`, `memberships = []`.

### 6.9 Error codes
Errors are RFC 7807 ProblemDetails with extra `code` and `traceId`. Codes: `invalid_credentials` (also returned while locked out — never reveals lockout or account existence), `too_many_attempts`, `rate_limited`, `validation_failed`, `no_active_tenant`, `tenant_not_available`, `pre_auth_required`, `refresh_missing`, `refresh_invalid`, `refresh_race`, `token_reused`, `token_revoked`, `token_invalid`, `session_revoked`, `membership_inactive`, `tenant_suspended`, `tenant_token_not_allowed`, `platform_token_not_allowed`, `tenant_required`, `invite_invalid`, `invite_requires_login`, `invite_new_user_only`, `invalid_reset`, `password_invalid`, `current_password_invalid`, `origin_rejected`, `platform_admin_no_membership`, `already_member`, `unauthorized`, `forbidden`, `not_found`, `server_error`.

## 7. Password & security policy

- Min length 10, require 3 of 4 character classes; block top common passwords.
- Rate limit `/api/auth/*` per IP (fixed window): credential endpoints (login, select-tenant, invite, forgot/reset/change password) **10/min**; session endpoints (refresh, me, logout, switch-tenant) **60/min**, so several tabs behind one office IP keep working. Login is additionally limited to **10/min per email**. All limits are configurable (`RateLimit:*`, `Jwt:LoginAttemptsPerEmailPerMinute`).
- Auth events of a tenant session go to that tenant's `AuditLog`; events without a tenant (failed login, platform login, password-reset request/reset) go to `PlatformAuditLog`.
- HTTPS only; HSTS in production.
- All auth events audited: `auth.login.success|failure`, `auth.logout`, `auth.refresh.reuse_detected`, `auth.password.changed|reset`, `auth.invite.accepted`, `auth.tenant.switched`.

## 8. Angular

```
core/auth/
  auth.service.ts          // login, selectTenant, refresh, logout, me; accessToken = signal<string|null>
  auth.store.ts            // user, session, permissions (signals) — populated from /me
  auth.interceptor.ts      // attach Bearer; on 401 → single-flight refresh → retry once; else logout
  auth.guard.ts            // requires session
  guest.guard.ts           // login pages only when logged out
  platform.guard.ts        // session.type === 'platform'
  app-init.ts              // provideAppInitializer: try refresh → me (silent restore after reload)
features/auth/
  login/  select-tenant/  forgot-password/  reset-password/  accept-invite/
```
- Access token never in localStorage/sessionStorage.
- `withCredentials: true` only for `/api/auth/*` calls (same origin anyway).
- Single-flight refresh: concurrent 401s wait on one refresh promise.
- Login screens use the M00 auth layout (split screen, teal brand panel, dark/light aware).

## 9. API summary

| Method | Route | Auth |
|---|---|---|
| POST | `/api/auth/login` | anonymous |
| POST | `/api/auth/select-tenant` | pre-auth token |
| POST | `/api/auth/refresh` | refresh cookie |
| POST | `/api/auth/switch-tenant` | access token |
| POST | `/api/auth/logout` · `/logout-all` | access token |
| GET | `/api/auth/me` | access token |
| GET/POST | `/api/auth/invite/{token}` · `/invite/accept` · `/invite/accept-existing` | anonymous + invite token (+ password for existing users) |
| POST | `/api/auth/forgot-password` · `/reset-password` | anonymous |
| POST | `/api/auth/change-password` | access token |

## 10. Checklist

### Backend
- [x] Port analysis done (§3 filled) and approved
- [x] `AppUser` + `IdentityUserContext<AppUser, Guid>`; remove any Identity role usage
- [x] Password/lockout options configured
- [x] JWT issuing service (tenant / platform / pre-auth variants)
- [x] RefreshToken entity, hashing, rotation, family revocation, reuse detection — AuthSession = family (Q2), 10 s race grace (Q4)
- [x] Refresh cookie settings
- [x] Endpoints §9
- [x] Invite entity + accept flow
- [x] Forgot/reset/change password + TokenVersion bumps
- [x] Rate limiting on `/api/auth/*`
- [x] Auth audit events
- [x] SMTP email sender + templates (invite, reset) — queued (in-process) + dev-mailbox fallback in Development

### Frontend
- [x] AuthService / AuthStore (signals) — `AuthApi` + `AuthStore` (access token in a signal only)
- [x] Interceptor with single-flight refresh — plus cross-tab Web Locks + one retry on `refresh_race`
- [x] Guards (auth, guest, platform) — + tenantGuard
- [x] App initializer silent restore
- [x] Screens: login, select-tenant, forgot, reset, accept-invite (spartan/ui, light/dark) — verified light + dark + mobile (headless Chrome)

### Tests
- [x] Login: 0 / 1 / many memberships paths
- [x] Suspended tenant excluded from login choices
- [x] Refresh rotation + reuse detection revokes family
- [x] TokenVersion bump invalidates access + refresh
- [x] Lockout after 5 failures
- [x] Pre-auth token rejected everywhere except select-tenant

## 11. Definition of Done
- [x] Checklist complete, tests green
- [x] No access token persisted in browser storage (verified in DevTools) — headless Chrome: storage holds only `theme`; refresh cookie not readable by JS
- [ ] Works on Plesk staging over HTTPS — **open**: no staging site yet (B1/B3)
- [x] PROJECT_STATUS.md updated

## 12. Changelog
- 2026-09-28 — Spec created.
- 2026-10-01 — §6.7a added: admin-set password + forced change at first login (D11). Spec only.
- 2026-09-29 — §3 port inventory filled (report 01). §4–§6 updated for decisions Q1 (no CSRF), Q2 (AuthSession = family), Q4 (refresh race grace window), Q5 (per-request sid check), Q6 (existing-user invite needs password), Q7 (platform admins have no memberships); Q3/Q8 deferred (§6.5a); §6.9 error codes.
