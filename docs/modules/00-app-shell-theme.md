# M00 — App Shell & Theme (~~Teal~~ RealTec, Light/Dark)

**Status:** 🟦 Spec ready  **Phase:** 1 — Foundation
**UI kit:** spartan/ui (helm + brain) + Tailwind CSS · Grids: spartan data table (TanStack Table) · Charts: ngx-echarts
**AI note:** spartan/ui skills are installed in the editor — follow them for component usage; this file defines **our** tokens and rules on top.

---

## 1. Purpose

One consistent, dynamic look across the whole ERP: teal brand, light/dark/system modes, semantic color tokens only, compact data-dense layouts suitable for accounting screens.

## 2. Theme rules (non-negotiable)

1. **Never hardcode colors** in components (`#0f766e`, `bg-teal-700`, inline styles). Use semantic tokens only: `bg-primary`, `text-muted-foreground`, `border-border`, `bg-card`, `text-destructive`, `bg-success/10` …
2. Every screen must look correct in **light and dark** before it's "done".
3. Status meaning is carried by **text/icon + color**, never color alone (accessibility).
4. The list table and ECharts read colors from the same CSS variables — no separate palettes.
5. Money: right-aligned, `tabular-nums`, PKR format `1,250,000.00`; negatives in `text-destructive` with minus sign.
6. Default density: compact (ERP). Base font 14px, tables 13px.
7. Components come from `src/app/ui` (spartan helm). Do not add Angular Material / PrimeNG / other kits.

## 3. Palette

> **2026-11-27: superseded by RealTec** (see §4). The teal table below is kept as history only.

Brand = Tailwind teal scale. Neutrals = slate.

| Token | teal | Hex |
|---|---|---|
| 50 | teal-50 | `#f0fdfa` |
| 100 | teal-100 | `#ccfbf1` |
| 200 | teal-200 | `#99f6e4` |
| 300 | teal-300 | `#5eead4` |
| 400 | teal-400 | `#2dd4bf` |
| 500 | teal-500 | `#14b8a6` |
| 600 | teal-600 | `#0d9488` |
| 700 | teal-700 | `#0f766e` |
| 800 | teal-800 | `#115e59` |
| 900 | teal-900 | `#134e4a` |
| 950 | teal-950 | `#042f2e` |

Contrast decisions: light-mode primary = **teal-700** (white text passes WCAG AA; teal-600 does not). Dark-mode primary = **teal-400** with teal-950 text.

## 4. Tokens — `frontend/src/styles.css` (tokens section)

> **2026-11-27 — RealTec replaced teal.** The live values in `frontend/src/styles.css` are the RealTec semantic tokens
> (source: `realtec-color-tokens.css`; light = paper/ink, dark = navy + cyan), under the same spartan variable names
> (`--background`, `--primary`, `--sidebar`, `--chart-1..6` …). RealTec extras are exposed to Tailwind in `@theme inline`:
> `--primary-hover`, `--primary-text`, `--surface-2`, `--text-body`, `--success-soft`, `--warning-soft`, `--warning-text`,
> `--destructive-soft`, `--info-soft`, `--shadow-card`, `--shadow-primary` → use `bg-surface-2`, `bg-success-soft`,
> `text-warning-text`, `text-primary-text` … never hex. The list table (spartan helm table)
> uses the same tokens. `styles.css` stays the only file with raw colours. The teal block below is history only.
> Audit 2026-11-27: no hex, `rgb()`, `teal-*`, `slate-*` or other raw palette classes in `src/app` (incl. `ui/`).

> If spartan/ui's generated theme uses different variable names, keep spartan's names and map these values onto them. Do not create a second token system.

```css
@import "tailwindcss";

@custom-variant dark (&:where(.dark, .dark *));

:root {
  --radius: 0.5rem;

  --background: #ffffff;
  --foreground: #0f172a;
  --card: #ffffff;
  --card-foreground: #0f172a;
  --popover: #ffffff;
  --popover-foreground: #0f172a;

  --primary: #0f766e;             /* teal-700 */
  --primary-foreground: #f0fdfa;
  --secondary: #f0fdfa;           /* teal-50 */
  --secondary-foreground: #134e4a;
  --muted: #f1f5f9;
  --muted-foreground: #64748b;
  --accent: #ccfbf1;              /* teal-100 */
  --accent-foreground: #134e4a;
  --destructive: #dc2626;
  --destructive-foreground: #ffffff;

  --border: #e2e8f0;
  --input: #e2e8f0;
  --ring: #14b8a6;                /* teal-500 */

  --success: #15803d;  --success-foreground: #ffffff;
  --warning: #b45309;  --warning-foreground: #ffffff;
  --info:    #0369a1;  --info-foreground:    #ffffff;

  --sidebar: #f8fafc;
  --sidebar-foreground: #0f172a;
  --sidebar-primary: #0f766e;
  --sidebar-primary-foreground: #f0fdfa;
  --sidebar-accent: #ccfbf1;
  --sidebar-accent-foreground: #134e4a;
  --sidebar-border: #e2e8f0;

  --chart-1: #0d9488;  --chart-2: #f59e0b;  --chart-3: #6366f1;
  --chart-4: #e11d48;  --chart-5: #0ea5e9;  --chart-6: #65a30d;
}

.dark {
  --background: #020617;
  --foreground: #f1f5f9;
  --card: #0f172a;
  --card-foreground: #f1f5f9;
  --popover: #0f172a;
  --popover-foreground: #f1f5f9;

  --primary: #2dd4bf;             /* teal-400 */
  --primary-foreground: #042f2e;
  --secondary: #134e4a;
  --secondary-foreground: #ccfbf1;
  --muted: #1e293b;
  --muted-foreground: #94a3b8;
  --accent: #115e59;
  --accent-foreground: #f0fdfa;
  --destructive: #dc2626;
  --destructive-foreground: #ffffff;

  --border: #1e293b;
  --input: #334155;
  --ring: #2dd4bf;

  --success: #22c55e;  --success-foreground: #052e16;
  --warning: #f59e0b;  --warning-foreground: #451a03;
  --info:    #38bdf8;  --info-foreground:    #082f49;

  --sidebar: #0b1220;
  --sidebar-foreground: #e2e8f0;
  --sidebar-primary: #2dd4bf;
  --sidebar-primary-foreground: #042f2e;
  --sidebar-accent: #134e4a;
  --sidebar-accent-foreground: #ccfbf1;
  --sidebar-border: #1e293b;

  --chart-1: #2dd4bf;  --chart-2: #fbbf24;  --chart-3: #818cf8;
  --chart-4: #fb7185;  --chart-5: #38bdf8;  --chart-6: #a3e635;
}

@theme inline {
  --color-background: var(--background);
  --color-foreground: var(--foreground);
  --color-card: var(--card);
  --color-card-foreground: var(--card-foreground);
  --color-popover: var(--popover);
  --color-popover-foreground: var(--popover-foreground);
  --color-primary: var(--primary);
  --color-primary-foreground: var(--primary-foreground);
  --color-secondary: var(--secondary);
  --color-secondary-foreground: var(--secondary-foreground);
  --color-muted: var(--muted);
  --color-muted-foreground: var(--muted-foreground);
  --color-accent: var(--accent);
  --color-accent-foreground: var(--accent-foreground);
  --color-destructive: var(--destructive);
  --color-destructive-foreground: var(--destructive-foreground);
  --color-border: var(--border);
  --color-input: var(--input);
  --color-ring: var(--ring);
  --color-success: var(--success);
  --color-success-foreground: var(--success-foreground);
  --color-warning: var(--warning);
  --color-warning-foreground: var(--warning-foreground);
  --color-info: var(--info);
  --color-info-foreground: var(--info-foreground);
  --color-sidebar: var(--sidebar);
  --color-sidebar-foreground: var(--sidebar-foreground);
  --color-sidebar-primary: var(--sidebar-primary);
  --color-sidebar-primary-foreground: var(--sidebar-primary-foreground);
  --color-sidebar-accent: var(--sidebar-accent);
  --color-sidebar-accent-foreground: var(--sidebar-accent-foreground);
  --color-sidebar-border: var(--sidebar-border);
  --color-chart-1: var(--chart-1);
  --color-chart-2: var(--chart-2);
  --color-chart-3: var(--chart-3);
  --color-chart-4: var(--chart-4);
  --color-chart-5: var(--chart-5);
  --color-chart-6: var(--chart-6);
  --radius-sm: calc(var(--radius) - 4px);
  --radius-md: calc(var(--radius) - 2px);
  --radius-lg: var(--radius);
  --radius-xl: calc(var(--radius) + 4px);
  --font-sans: "Inter", ui-sans-serif, system-ui, sans-serif;
}
```

## 5. Theme service (light / dark / system)

```ts
// core/theme/theme.service.ts
export type ThemeMode = 'light' | 'dark' | 'system';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly media = window.matchMedia('(prefers-color-scheme: dark)');
  readonly mode = signal<ThemeMode>(this.read());
  readonly isDark = computed(() =>
    this.mode() === 'dark' || (this.mode() === 'system' && this.systemDark()));
  private readonly systemDark = signal(this.media.matches);

  constructor() {
    this.media.addEventListener('change', e => this.systemDark.set(e.matches));
    effect(() => {
      document.documentElement.classList.toggle('dark', this.isDark());
      try { localStorage.setItem('theme', this.mode()); } catch {}
    });
  }
  set(mode: ThemeMode) { this.mode.set(mode); }
  private read(): ThemeMode {
    try { return (localStorage.getItem('theme') as ThemeMode) ?? 'system'; } catch { return 'system'; }
  }
}
```

No-flash script in `index.html` `<head>` (runs before Angular boots):
```html
<script>
  try {
    var m = localStorage.getItem('theme') || 'system';
    var d = m === 'dark' || (m === 'system' && matchMedia('(prefers-color-scheme: dark)').matches);
    if (d) document.documentElement.classList.add('dark');
  } catch (e) {}
</script>
```
Theme toggle (Light / Dark / System) lives in the top-bar user menu. (Later: save preference per user on server.)

### 5.1 Implementation notes (2026-09-29)
- spartan/ui 1.5 CLI (`style: vega`), helm in `frontend/src/app/ui`, Tailwind v4 via `@tailwindcss/postcss`.
- Tokens live in `frontend/src/styles.css` using spartan's variable names (light `:root`, dark `:root.dark`) with the §4 teal values; EAS extras (`success`, `warning`, `info`, `chart-6`) are exposed through `@theme inline`.
- The no-flash script is the static file `public/theme-init.js` (not inline) so the SPA CSP stays `script-src 'self'`.
- Inter is self-hosted (`@fontsource-variable/inter`) — CSP `font-src 'self'`.

### 5.2 RTL (prepared, not enabled yet)
- `core/theme/direction.service.ts` sets `dir` (+ optional `lang`) on `<html>`; `theme-init.js` restores it before boot. Default `ltr`; no UI switch yet (planned with an Urdu locale). Changing direction reloads the page so CDK overlays pick up the new `Directionality`.
- **Rule:** use logical utilities only — `ms-/me-`, `ps-/pe-`, `start-/end-`, `text-start/end`, `border-s/e`, `rounded-s/e`. Never `ml-/mr-/pl-/pr-/left-/right-/text-left/right`. Directional icons (arrows) get `rtl:rotate-180`. spartan helm components already use logical classes.

## 6. List table & ECharts theming

- **List table** (`app-data-grid`, replaced AG Grid on 2026-12-21): spartan helm table + TanStack Table v9. Columns are a small `ColDef` (`shared/components/data-grid/grid-column.ts`: field / valueGetter / valueFormatter / cellRenderer with a `params` input / cellClass / type `rightAligned` / widths / tooltip / hide). Every column sorts (ascending first). Toolbar: Filter box (`search`), the page's own filters (`[gridFilters]`, one row like the spartan example), Export (`exportable`: Excel or PDF on the letterhead of the rows as shown, all pages; server-paged lists pass `exportRows`) and View (`columnsMenu`: row height, columns). Row checkboxes (`selectable`, `selectionChange`, Shift+click ranges) open a bar with the count, select all, export, clear and the page's `[gridBulk]` actions. Footer: "Showing 1–10 of 23", rows per page (10/25/50/100), page n of m. Row height, rows per page and hidden columns are kept per page in localStorage. Colours come from the theme tokens, so there is no separate grid theme.
- **ECharts**: `shared/charts/chart-theme.ts` reads `getComputedStyle(document.documentElement)` for `--chart-1..6`, `--foreground`, `--muted-foreground`, `--border` and registers `eas-light` / `eas-dark`. Charts re-init when `ThemeService.isDark()` changes.

## 7. App shell layout

```
┌──────────────────────────────────────────────────────────────┐
│ Top bar: [≡] Logo  · Tenant switcher ·        🔍  🔔  (User ▾)│  ← user menu: profile, theme, logout
├────────────┬─────────────────────────────────────────────────┤
│ Sidebar    │ Breadcrumbs                                      │
│ (collapsible│ Page header: title · actions (right)            │
│  permission │─────────────────────────────────────────────────│
│  -filtered) │ Content (cards / AG Grid / forms)               │
└────────────┴─────────────────────────────────────────────────┘
```
- `core/layout/`: `app-shell`, `top-bar`, `sidebar`, `breadcrumbs`, `page-header`
- `core/layout/menu.config.ts`: `{ label, icon, route, permission?, children? }` — filtered by PermissionService
- Sidebar collapsed state remembered (localStorage, try/catch)
- Layouts: `AuthLayout` (split: teal brand panel + form), `AppLayout` (tenant), `PlatformLayout` (same shell, "EAS Platform" badge, platform menu)
- Mobile: sidebar becomes a sheet; tables scroll horizontally inside their card only
- Feedback: spartan toast (sonner) for success/error; ProblemDetails `title` shown to user
- Empty, loading (skeleton) and error states required for every list

## 8. Shared building blocks (Phase 1)

- [x] `page-header` (title, subtitle, actions slot) — shared/components/page-header
- [x] `status-badge` (variant: success/warning/danger/info/neutral + text) — icon + text + semantic color
- [x] `money` pipe (PKR default, currency param), `date` pipe (dd-MMM-yyyy, Asia/Karachi) — money + appDate pipes (fixed 3-letter months)
- [x] `confirm-dialog` service (destructive variant) — ConfirmService over spartan HlmDialogService
- [x] `form-field` wrapper (label, hint, error from reactive form control) — spartan `hlmField` used directly (label/description/error) — no extra wrapper needed
- [x] `data-grid` list table — spartan helm table + TanStack Table (AG Grid until 2026-12-21): sorting, client pages, search, page filters in the toolbar, Export (Excel/PDF), View (row height, columns), row selection with bulk bar, RTL, loading/empty/error states; large lists page server-side via `app-pager`
- [x] `empty-state` — spartan `empty`
- [x] `table-skeleton` — loading state of every list: a table with the real column headers and skeleton cells (used by `data-grid` and `activity-list`)
- [x] `entity-select` — searchable dropdown for master records (spartan popover + command); `creatable` adds `Create "name"` inside the list
- [x] `ConfirmService.remove({ what, description, request, success })` — the single delete flow (confirm popup → request → toast; API refusal shown as the error toast)

### 8.1 Screen rules (2026-10-01)
- **Data entry happens on routed pages**, never in side drawers: `…/new`, `…/:id/edit`. A page = `app-page-header` + a presentational form component (cards) + Save / Cancel. Sheets are used only by the mobile sidebar.
- **Every list has row actions** (`ActionsCell`): Open/Edit and, where the record can be deleted, Delete (destructive, last). Detail screens repeat Edit/Delete in the header.
- **Delete always asks first** through `ConfirmService.remove`; after success the list reloads or the detail screen returns to its list.
- **Loading**: lists show `app-table-skeleton`; the whole app shows the full-page loader until the first screen is ready.

### 8.2 Full-page loader (2026-10-01)
- `index.html` contains `#app-splash` (styles in `styles.css`, tokens only). It is visible from the first paint and removed by `core/layout/splash.ts` after the first finished navigation (session restore + guards + lazy chunk), with a short fade.
- Animation: `public/splash.js` looks for `public/splash/loader.json` (a Lottie file). If present it loads `vendor/lottie_light.min.js` (copied from `lottie-web`, CSP stays `script-src 'self'`) and plays it, re-tinted to the theme: hue/saturation from `--primary`, each shape keeps its lightness, greys stay grey. If absent, the built-in SVG logo animation (CSS, `--primary` tile + `--primary-foreground` marks) is shown. Since 2026-11-28 `loader.json` is the EAS ERP mark (original artwork, generated by `frontend/scripts/make-splash-loader.py`).
- To use a LottieFiles animation: download it as **Lottie JSON** and save it as `frontend/public/splash/loader.json`. Keep the licence note of the animation in `public/splash/LICENSE.txt`.

## 9. Checklist
- [x] Angular workspace + Tailwind + spartan/ui CLI initialized; helm components in `src/app/ui` — Angular 22.2, spartan 1.5, Tailwind 4.3
- [x] `theme.css` tokens (§4) wired — in `src/styles.css` (spartan names)
- [x] ThemeService + no-flash script + toggle — toggle in auth layout + temporary landing; top-bar user menu comes with the App shell
- [x] Shell layouts (Auth / App / Platform) — Auth layout done; App + Platform shells pending
- [x] Permission-filtered sidebar
- [x] Shared building blocks (§8)
- [ ] List table + ECharts themes — the list table uses the tokens directly; ECharts themes deferred until the first chart (Phase 2 dashboard)
- [x] Inter font loaded; `tabular-nums` utility for numbers — Inter self-hosted; tabular-nums is a Tailwind core utility

## 10. Definition of Done
- [x] Login, select-tenant, users, roles, platform tenants screens verified in light + dark — headless Chrome gate run (+ mobile, + RTL preview)
- [x] No hardcoded color found by search (`#[0-9a-f]{3,6}` / `teal-` in components outside `theme.css`)
- [x] PROJECT_STATUS.md updated

## 11. Changelog
- 2026-09-28 — Spec created.
- 2026-10-01 — Sidebar always starts open. Table-shaped list skeleton, entity-select, single delete flow, forms on routed pages (sheets removed from data entry), full-page loader with optional Lottie.
- 2026-11-27 — RealTec theme replaces teal (§4); component colour audit clean. Top bar gains the live-updates badge (Live / Reconnecting / Offline, ERP module 01 §3).
- 2026-09-29 — Workspace, tokens, ThemeService, RTL-ready DirectionService, Auth/App/Platform shells, shared blocks, AG Grid theme. ECharts themes deferred to the first chart.
