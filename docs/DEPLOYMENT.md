# EAS Property ERP — Local setup, secrets & deployment

> Never paste a secret value into this file, a commit, a ticket or a chat. Refer to keys by **name** only.

## 1. Repository layout

```
eas-properties/            workspace folder — root git repo holds docs/ + .cursorrules only
├── api/                   SEPARATE git repo: .NET 10 solution (EAS.PropertyERP.slnx) — src/ + tests/
├── frontend/              SEPARATE git repo: Angular 22 + spartan/ui + Tailwind 4
└── docs/
```

**Single site:** production runs ONE IIS site. `ng build` writes the Angular app straight into
`api/src/EAS.PropertyERP.Api/wwwroot/` (`outputPath` in `frontend/angular.json`), the API serves it as static
files with an SPA fallback, and the API lives under `/api`. Same origin → no CORS; the refresh cookie is
`SameSite=Strict`. `wwwroot/` is generated and git-ignored.

## 2. Secrets — where each value lives

| Key | Development | Production (Plesk/IIS) |
|---|---|---|
| `ConnectionStrings:Default` | `dotnet user-secrets` | server-only `appsettings.Production.json` |
| `ConnectionStrings:Test` | `dotnet user-secrets` (used by the test harness) | — |
| `Jwt:SigningKey` (≥ 32 bytes; 64 random bytes recommended) | `dotnet user-secrets` | server-only `appsettings.Production.json` |
| `Smtp:Host` / `Smtp:Port` / `Smtp:User` / `Smtp:Password` / `Smtp:FromEmail` | optional (empty → emails written to `dev-mailbox/`) | server-only `appsettings.Production.json` (**required**) |
| `App:PublicBaseUrl` | `appsettings.Development.json` (`http://localhost:4200`) | server-only `appsettings.Production.json` (e.g. `https://erp.example.com`) |
| `DataProtection:KeysPath` | not needed | server-only file, e.g. `C:\inetpub\eas-erp\App_Data\keys` |
| `DevSeed:Password` (+ optional `DevSeed:*Email`) | `dotnet user-secrets` | **never** (seeder runs only in Development) |
| `PlatformAdmin:Email` / `PlatformAdmin:Password` / optional `PlatformAdmin:FullName` | `dotnet user-secrets` (only if you want a second admin besides the dev seed) | environment variables for ONE run of `seed-platform-admin` (§4.1), then removed |
| `Jobs:RunServer` / `Jobs:PrepareSchema` / `Jobs:WorkerCount` | defaults (true / true / 5) | `Jobs:PrepareSchema = false` once the Hangfire schema is installed (§3.1) |

Rules:
- `appsettings.json` / `appsettings.Development.json` hold **placeholders only** (empty strings).
- The app **refuses to start** (`ValidateOnStart`) if `ConnectionStrings:Default` is missing or `Jwt:SigningKey`
  is missing / shorter than 32 bytes, or if `Smtp:Host` is empty outside Development.
- `ASPNETCORE_ENVIRONMENT` decides which secrets are used: `Development` → user-secrets are loaded
  automatically; `Production` → user-secrets are NOT loaded, only the server-only file (+ environment variables).

### 2.1 Development secrets (once per machine)

```powershell
cd api
dotnet user-secrets set "ConnectionStrings:Default" "<dev connection string>" --project src/EAS.PropertyERP.Api
dotnet user-secrets set "ConnectionStrings:Test"    "<test connection string>" --project src/EAS.PropertyERP.Api
# random 64-byte key:
dotnet user-secrets set "Jwt:SigningKey" "$([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(64)))" --project src/EAS.PropertyERP.Api
dotnet user-secrets set "DevSeed:Password" "<10+ chars, 3 of 4 classes>" --project src/EAS.PropertyERP.Api
dotnet user-secrets list --project src/EAS.PropertyERP.Api     # shows values — do not screenshot/paste
```

Dev database: `EASPropertyERP_Dev`, test database: `EASPropertyERP_Test`, both on the existing dev SQL Server,
login `eas_erp_dev_app` (`db_owner` on those two databases only; never `sa`).

### 2.2 Production secrets (Plesk / IIS)

Create `appsettings.Production.json` **directly on the server** next to `EAS.PropertyERP.Api.dll`:

```json
{
  "ConnectionStrings": { "Default": "<production connection string>" },
  "Jwt": { "SigningKey": "<64 random bytes, base64>" },
  "App": { "PublicBaseUrl": "https://<site host>" },
  "Smtp": { "Host": "<host>", "Port": 587, "User": "<user>", "Password": "<password>", "FromEmail": "<from>" },
  "DataProtection": { "KeysPath": "C:\\inetpub\\<site>\\App_Data\\keys" }
}
```

Protection of that file:
- It is in `.gitignore`, so it can never be committed.
- `EAS.PropertyERP.Api.csproj` marks it `CopyToOutputDirectory/CopyToPublishDirectory = Never`, so publish never ships it.
- `MsDeploySkipRules` in the csproj stop **Web Deploy** from deleting or overwriting it (and the `App_Data\keys`
  folder), even with "Remove additional files at destination" enabled.
- NTFS: grant read only to the site's app-pool identity (`IIS AppPool\<pool>`), remove Users/Everyone.

Set on the IIS site (Plesk → ASP.NET Core settings / web.config): `ASPNETCORE_ENVIRONMENT=Production`.

## 3. Database

```powershell
cd api
dotnet ef database update --project src/EAS.PropertyERP.Infrastructure --startup-project src/EAS.PropertyERP.Api
```

The first migration also runs `Persistence/Rls/001_tenant_policy.sql` (RLS schema, predicate function, security
policy). Production: generate an idempotent script and run it with a DBA login:
`dotnet ef migrations script --idempotent -o migrate.sql --project src/EAS.PropertyERP.Infrastructure --startup-project src/EAS.PropertyERP.Api`.
The production app login needs only data read/write + execute — not `db_owner`.

Migrations so far: `Initial` (tenancy, identity, audit + RLS 001) and `AccessControl` (roles/permissions + RLS 002).

The `ReadCommittedSnapshot` migration switches the database to READ_COMMITTED_SNAPSHOT (readers never wait for a
posting's locks). It runs `ALTER DATABASE` outside a transaction with `ROLLBACK IMMEDIATE`, which ends other
sessions for a moment: run that script at deploy time, with the DBA login. Check: `SELECT is_read_committed_snapshot_on
FROM sys.databases WHERE name = DB_NAME()` gives 1. Keep Query Store on (the default on new databases) to find slow
queries later.

### 3.1 Hangfire (background jobs)

Hangfire uses the same database, schema `[HangFire]`. With `Jobs:PrepareSchema = true` (default) it creates/upgrades
its tables on start — this needs DDL rights (fine for the dev login, which is `db_owner` on the dev/test DBs).
Production: start once with a DBA login or run Hangfire's install script, then set `Jobs:PrepareSchema = false` so the
app login needs only read/write/execute. Emails are sent by a Hangfire job; the job argument (which may contain a
one-time link) is encrypted with ASP.NET Data Protection — keep `DataProtection:KeysPath` stable in production or
queued emails cannot be decrypted after a key change.

Dashboard: `/jobs`, EAS platform admins only. In the app: Platform → **Background jobs** (it first calls
`POST /api/platform/jobs-session`, which sets a 30-minute httpOnly cookie scoped to `/jobs`, then opens the dashboard).

SQL Server edition: the dev server is SQL Server 2022 **Express** (10 GB per database). Production edition is
still to confirm (PROJECT_STATUS B2/B2a). RLS needs SQL Server 2016 SP1+ (any edition).

## 4. Run locally

```powershell
# API (http://localhost:5185, https://localhost:7170) — seeds dev data on start when DevSeed:Password is set
cd api
dotnet run --project src/EAS.PropertyERP.Api --launch-profile https

# Frontend (http://localhost:4200, proxies /api → API)
cd frontend
npm install
npm start
```

Dev seed accounts (password = `DevSeed:Password`): `platform.admin@eas-dev.local` (platform),
`owner.a@eas-dev.local` (Tenant A), `owner.b@eas-dev.local` (Tenant B), `both@eas-dev.local` (A + B → tenant picker),
`no.tenant@eas-dev.local` (no membership → error). The pending invite for `invitee@eas-dev.local` is written to
`api/src/EAS.PropertyERP.Api/dev-mailbox/` (open the `.txt`, copy the link).

### 4.1 First platform admin (CLI — never via the API)

```powershell
# Development (reads user-secrets):
cd api
dotnet user-secrets set "PlatformAdmin:Email" "<eas admin email>" --project src/EAS.PropertyERP.Api
dotnet user-secrets set "PlatformAdmin:Password" "<10+ chars, 3 of 4 classes>" --project src/EAS.PropertyERP.Api
dotnet run --project src/EAS.PropertyERP.Api -- seed-platform-admin

# Server (PowerShell in the site folder; values only in this session):
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:PlatformAdmin__Email = "<eas admin email>"
$env:PlatformAdmin__Password = "<password>"
.\EAS.PropertyERP.Api.exe seed-platform-admin
Remove-Item Env:PlatformAdmin__Password
```

Idempotent (exit 0 if the admin exists); refuses an email that already belongs to a tenant user (decision Q7); never
prints the password. Exit codes: 2 missing config, 3 pending migrations, 4 tenant user, 5 password policy.

## 5. Build & publish (single site)

```powershell
cd frontend
npm run build              # → api/src/EAS.PropertyERP.Api/wwwroot/
cd ../api
dotnet publish src/EAS.PropertyERP.Api -c Release -o ../publish
```

Deploy `publish/` with Web Deploy (Plesk) or copy it. The server-only `appsettings.Production.json` stays in place.

### 5.1 Speed settings in front of the app

The app already compresses (Brotli/gzip) and sets caching: hashed files (`main-XXXXXXXX.js`) are cached for a year,
`index.html` is re-checked on every visit. The proxy must not undo that:

- **WebSockets** for the live hub `/api/hubs/live`, or SignalR falls back to slow polling.
  Nginx: `proxy_http_version 1.1; proxy_set_header Upgrade $http_upgrade; proxy_set_header Connection $connection_upgrade;`
  (with `map $http_upgrade $connection_upgrade { default upgrade; '' close; }`) and `proxy_read_timeout 1h;` on that location.
  IIS: install the *WebSocket Protocol* feature.
- **HTTP/2** on the TLS listener (`listen 443 ssl http2;`), and keep-alive to Kestrel (`keepalive 16;` in the upstream).
- **No second compression and no caching of `/api`** by the proxy: the app's `Cache-Control` headers decide.
- Database on the same machine (localhost): every query is a round trip.

## 6. Secret scanning (gitleaks pre-commit)

```powershell
winget install gitleaks          # or: scoop install gitleaks
git config core.hooksPath .githooks
```

`.githooks/pre-commit` runs `gitleaks protect --staged --config .gitleaks.toml` and blocks the commit if a secret
is found. Full-history scan: `gitleaks detect --config .gitleaks.toml --redact`.

## 7. Tests

```powershell
cd api
dotnet test      # isolation T1–T15 + M02 + M03 + platform tests, against EASPropertyERP_Test (reset each run)

cd ../frontend
npx ng test --watch=false
```

The backend suite talks to the remote dev SQL Server; expect ~10 minutes (much longer when that server is slow).

The harness refuses to run unless the test database name ends with `_Test`.
