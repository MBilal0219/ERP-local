# Module 01: Foundation (tenancy and login, theme, real-time updates)

Already mostly built in the property app (`D:\Development\eas-properties`): multitenancy with SQL Server
row-level security, login with JWT + refresh cookie, platform super admin, organizations and tenants.
This module finishes it and adds the two things every later screen depends on: the theme and live updates.

## 1. Finish tenancy and login
- Keep everything in `.cursorrules` (TenantId only from the JWT, fail closed, RLS on every tenant table,
  composite FKs, audit every change).
- Close the open items in the property app's `PROJECT_STATUS.md` (RLS and HTTPS on the Plesk server).
- Rename the product from "Property ERP" to the ERP name in titles, emails and docs (code namespaces can
  stay `EAS.PropertyERP.*` for now; renaming them is a separate, mechanical task).

## 2. Theme: RealTec colours, light and dark, from day one
Source: `/mnt/project-files/theme/realtec-color-tokens.css` (also at `eas-properties/realtec-color-tokens.css`).

- `frontend/src/styles.css` is the only file with raw colours. Replace its teal values in `:root` (light)
  and `:root.dark` (dark) with the RealTec semantic values (same variable names: `--background`,
  `--primary`, `--sidebar`, `--chart-1..6` ...). Light = paper/ink, dark = navy + cyan.
- Add the RealTec extras the teal theme did not have: `--primary-hover`, `--primary-text`, `--surface-2`,
  `--text-body`, `--success-soft`, `--warning-soft`, `--warning-text`, `--destructive-soft`, `--info-soft`,
  shadows. Expose them to Tailwind in `@theme inline` (e.g. `--color-surface-2`, `--color-success-soft`)
  so components use `bg-surface-2`, `bg-success-soft`, never hex.
- AG Grid theme (`shared/components/data-grid/grid-theme.ts`) and the future ECharts `eas-light` /
  `eas-dark` themes read the same CSS variables, so grids and charts switch with the theme.
- `ThemeService` (light / dark / system) and `public/theme-init.js` stay as they are.
- Update `docs/modules/00-app-shell-theme.md` §4 to say RealTec replaced teal, and log the decision in
  `PROJECT_STATUS.md`.
- Check: every existing screen (login, dashboard, users, roles, audit, platform) in both modes; text
  contrast AA; focus ring visible.

## 3. Real-time updates (anything changes, the UI updates instantly)
Technology: **ASP.NET Core SignalR** (built into .NET, works on IIS/Plesk with WebSockets, falls back to
long polling). Frontend: `@microsoft/signalr`.

Server
- One hub `/api/hubs/live`, `[Authorize]`. On connect, the server reads `tid` (and branch ids, permissions)
  from the token and adds the connection to groups `tenant:{tid}` and `tenant:{tid}:branch:{bid}`.
  A client can never choose its own group.
- An `ILiveNotifier` service: `Publish(tenantId, branchId?, topic, payload)`. Topics are small events like
  `sales.invoice.posted`, `cash.changed`, `stock.changed`, `dashboard.changed`, `users.changed`.
- Services call it **after the database transaction commits** (EF `SaveChanges` succeeded), never before.
  Simplest: an outbox list on the DbContext flushed after commit.
- Payloads carry ids and the changed totals only, never data the receiver could not read through the API.
  If in doubt send just the topic and let the client re-fetch.
- Hub token: SignalR sends the access token as `access_token` query string for WebSockets; accept it only
  on the hub path. Refresh on reconnect.

Client
- `core/live/live.service.ts`: one connection per session, started after login, stopped at logout and on
  tenant switch, automatic reconnect with backoff, `on(topic)` returns an observable / signal.
- Pages subscribe to topics they show and re-fetch (or patch) their data. A list page shows a small
  "updated" pulse instead of jumping.
- Connection state in the top bar (Live / Reconnecting / Offline).

## Tables / config
- No new tables for SignalR. Optional `LiveEvents` table later if you need replay.
- IIS: enable the WebSocket protocol feature on the Plesk site.

## Done when
- Switching light/dark recolours every screen, grid and chart with RealTec colours, no hex in components.
- With two browsers logged into the same tenant, posting a sale in one updates the dashboard in the other
  within a second; a user of another tenant receives nothing.
