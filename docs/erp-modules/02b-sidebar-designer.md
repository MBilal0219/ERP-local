# Module 02b: Sidebar designer

## Purpose
Each company gets the sidebar that suits it. The super admin arranges a company's sidebar with drag and drop. A company that has
the **Sidebar design** module can do the same itself, for each role, and can then adjust it for a single user. The
result always looks and behaves like today's sidebar (sections, sub-menus, the collapsed icon rail with flyouts).

eas-accounts does this with forms and clicks (pick a parent, type a sort number, save). Here the same result comes from
drag and drop with a live preview.

## The one rule
**The sidebar arranges pages; it never grants them.** A user sees a page only when all three are true:
1. the page is in the user's sidebar,
2. the page's module is on for the company,
3. the user has the page's permission.

The server stays the authority (module 02 §4). Removing a page from the sidebar does not block its URL; taking away the
permission does.

## Fast and live (owner's rule, 2026-12-18)
- **Instant on login and refresh.** The resolved sidebar comes inside `GET api/auth/me`, the call the app already waits for
  before it shows anything (after login, and on refresh via the silent token restore). The first paint therefore already
  has the right sidebar, with no second request, no flicker and no "loading menu". It stays the same on every refresh
  until something is assigned or changed.
- **Live changes.** Granting or revoking a permission, changing a user's roles, switching a module, and publishing a
  layout all send a live event. The app already re-reads `/me` on `me`, `permissions` and `tenant` events, so the sidebar,
  buttons and route guards change at once, like the live dashboard. A user standing on a page that was just taken away
  goes back to the dashboard (this already exists). Publishing a layout sends `menu.changed`, handled the same way.

## Pages and operations
A module has many pages (forms), and a page has many operations. Both levels are permissions:
```
Module SALES
└─ Page  Sales invoices    (sales.invoices)   shown when: Sales.View
   ├─ operation  Enter and edit drafts          Sales.Manage
   └─ operation  Post and cancel                Sales.Post
└─ Page  Receivables       (sales.receivables) shown when: Sales.View
└─ Page  Sales rules       (sales.settings)    shown when: Sales.View
   └─ operation  Change the rules               Settings.Manage
```
- **Page level.** Each catalog page names the one permission that shows it in the sidebar and opens its route.
- **Operation level.** Each catalog page also lists its `operations`, the permissions of the buttons and actions on that
  page. The page hides a button the user lacks (`*hasPermission`), and the API refuses the call (`[HasPermission]`).
  Both are already the rule today.
- **One page per permission is not required.** `Accounts.View` opens several pages. The access matrix (role editor and the
  per-user Access tab) is therefore drawn **module → page → operations**, built from the catalog. Each permission shows once
  under its main page, and a note lists the other pages it also opens. The admin sees what a tick does in page and
  button terms, not as a bare code.
- **Splitting an operation later** (e.g. `Sales.Manage` into `Sales.Create`, `Sales.Edit` and `Sales.Delete`) means
  adding the new codes to the permission catalog and the page's `operations`. The existing startup sync adds new codes
  to the Admin role of every company, so nobody loses access when that happens.
- A user's Grant or Deny works on the same codes. Deny `Sales.Post` for one cashier: the Post button disappears for them
  live, and `POST api/sales/invoices/{id}/post` returns 403.

## Who does what
| Who | Where | Does |
|---|---|---|
| Super admin | Platform → Sidebar templates | Builds reusable sidebars (e.g. "Brass works", "Trading") |
| Super admin | Platform → Tenant → Sidebar tab | Applies a template to a company, or edits the company's sidebar directly |
| Company admin (module SIDEBAR_DESIGN + `Menu.Design`) | Administration → Sidebar design | Edits the company sidebar and gives a role its own sidebar |
| Company admin (`Users.Manage`; `Roles.Manage` for access) | Users → user → Sidebar & access | Adds or hides pages and grants or denies permissions for one user |
| User | the app | Sees the result; changes arrive live |

Without the SIDEBAR_DESIGN module, the company uses whatever the super admin set up. Permissions still filter it, so a
cashier never sees an empty Accounts section.

## Words used below
- **Page**: one screen from the code's page catalog (Sales invoices, Receivables …). Pages cannot be created in the designer.
- **Section**: a top-level heading in the sidebar (Overview, Sales, Accounts …).
- **Folder**: an item with a sub-menu and no page of its own (e.g. Cash & bank).
- **Layout**: one arrangement of sections, folders and pages.

## Depth
```
Section            Payments
└─ Level 1         ├─ Stock payments        (folder)
   └─ Level 2      │  ├─ Vendor payments    (page)
                   │  └─ Customer payments  (page)
                   └─ Cash book             (page)
```
- A page can sit at level 1 or 2. A folder can sit only at level 1, so it holds pages only.
- That is today's sidebar exactly (Accounts → Cash & bank → Cheques).
- `MaxMenuDepth = 2` is a single constant, checked in the designer and on the server. Raising it later is a one-line
  change, because the sidebar and flyouts already render any depth.
- Why not n-level: every extra level is another click or flyout to find a page, flyouts of flyouts run off the screen in
  the collapsed rail, and deep trees make drag and drop drop things in the wrong place.

## Which layout a user gets
```
code default  →  company layout  →  role layout (optional)  →  user changes (optional)
                (super admin or       (starts as a copy of       (only the differences)
                 company admin)        the company layout)
```
1. **Code default**: built from the page catalog and equal to today's `TENANT_MENU`. A new company starts with it.
2. **Company layout**: every role uses it unless the role has its own.
3. **Role layout**: "Customize for this role" copies the company layout, and from then on the two are separate. "Use
   the company sidebar again" deletes the copy.
4. **User changes**: these store only the differences: pages hidden and pages added (with where they go). They are not a
   copy, so later changes to the role still reach the user. "Reset to role" deletes them.

**A user with several roles:** the user's settings hold a "Sidebar from" role, which defaults to the first assigned role.
Pages from the other roles that the user may open but that are not placed go to "Other pages" (below).

**Other pages:** a section added at the bottom automatically. It holds every page the user may open that the layout neither
places nor hides on purpose. A newly built module, or a permission granted later, therefore never disappears. The
designer lists these pages with a **New** badge so the admin can place them.

**Hidden on purpose:** the layout keeps a `hidden` list. A hidden page is not in the sidebar or in Other pages, but the
search palette (Ctrl+K) still finds it when the user has the permission.

## Per-user access (needed for "one cashier gets more than another")
Today a user's permissions come only from their roles. This adds:
```
user_permission_overrides   tenant_id, user_id, permission_code, effect (Grant | Deny), set_by, set_at
```
- Effective permissions = (union of the user's roles + Grant) − Deny. Deny wins.
- The server's `[HasPermission]` check, the token/permission cache and the role-matrix screens all use the effective set.
- A Grant of a permission whose module is off still counts as not granted (module 02 §2).
- Every change is written to the audit log.

## Page catalog (code, backend)
`Core/Navigation/MenuCatalog.cs` is the single list of pages, and each page carries:

| Field | Example |
|---|---|
| `Key` (stable, never renamed) | `sales.invoices` |
| `Module` | `SALES` |
| `Permission` | `Sales.View` |
| `Route` | `/app/sales/invoices` |
| `Label`, `Icon` (defaults) | `Sales invoices`, `lucideReceipt` |
| `Exact` / `Action` | as in today's `MenuItem` |
| `Operations` | `Sales.Manage`, `Sales.Post` |

- Adding a screen means adding a line here. The code default layout is built from the same file.
- A frontend test checks that every catalog route exists in the Angular routes and every icon is registered in
  `menu-icons.ts`.
- The platform menu (`PLATFORM_MENU`) stays fixed in code; only company sidebars are designed.

## Tables
```
menu_layouts         id, tenant_id (null = platform template), kind (Template | Company | Role), role_id, name,
                     published_json, published_at, published_by, draft_json, draft_saved_at, row_version
user_menu_settings   tenant_id, user_id, menu_role_id, changes_json, updated_at
user_permission_overrides  (above)
```
- One Company row per tenant and at most one Role row per role (unique index).
- Templates are global rows written only by the platform (like `tenant_modules`). Company and role rows are tenant-owned
  with RLS, like every other table.
- Applying a template **copies** it. Later edits to the template do not change companies that already use it.

Layout JSON (both draft and published):
```json
{
  "v": 1,
  "sections": [
    { "id": "s1", "label": "Payments", "items": [
      { "type": "folder", "id": "f1", "label": "Stock payments", "icon": "lucideHandCoins", "items": [
        { "type": "page", "key": "purchasing.payables" },
        { "type": "page", "key": "sales.receivables", "label": "Customer payments" }
      ]},
      { "type": "page", "key": "accounts.cash-bank-book" }
    ]}
  ],
  "hidden": ["accounts.setup.levels"]
}
```
- A page's `label` and `icon` are written only when changed from the catalog default. A later rename in the catalog
  therefore still shows wherever the admin did not rename the page.
- Server checks on save: each key exists in the catalog; a key appears once in `sections` + `hidden`; depth ≤ `MaxMenuDepth`;
  labels are 1–40 characters; icons are in the allowed icon list; ids are unique.
- An unknown key (a page deleted from the code) is dropped quietly when the layout is read. It never causes an error.

User changes JSON:
```json
{ "hide": ["sales.settings"], "add": [ { "key": "sales.receivables", "under": "f1" } ] }
```
If `under` no longer exists in the role's layout, the page goes to Other pages.

## API
| Call | Permission |
|---|---|
| `GET api/me/menu`: the resolved sidebar for the current user | signed in |
| `GET api/menu/catalog`: pages of the company's enabled modules | `Menu.Design` |
| `GET/PUT api/menu/layouts/company` and `.../roles/{roleId}`: draft (autosave) | `Menu.Design` |
| `POST .../publish`, `POST .../discard-draft`, `DELETE .../roles/{roleId}` | `Menu.Design` |
| `GET/PUT api/users/{id}/menu` | `Users.Manage` |
| `GET/PUT api/users/{id}/permission-overrides` | `Roles.Manage` (the same right that edits role permissions) |
| `api/platform/menu-templates` CRUD, `POST api/platform/tenants/{id}/menu/apply-template` | platform |

- `GET api/me/menu` does the whole resolve on the server: pick the layout, apply the user's changes, drop pages whose module
  is off or permission is missing, drop empty folders and sections, then add Other pages. The client only maps keys to
  routes and icons.
- The resolved menu also comes inside `GET api/auth/me` (above). `api/me/menu` exists for the designer's preview.
- Publish sends `menu.changed`. A role, permission or module change already sends `permissions`, `me` or `tenant`. Open
  sessions re-read `/me`, so the sidebar updates without a reload.
- PUT and publish send `row_version`. If another admin published first, the server returns 409 and the screen says so and
  offers to reload.

## Screen: Sidebar design
```
┌ Sidebar design ─────────────────────────────────────────────────────────────────────────────┐
│ Editing [Company sidebar ▾]   ● Draft · saved 10:42      [↶][↷]  [Preview as ▾]  [Discard] [Publish] │
├──────────────────┬──────────────────────────────────┬─────────────────────────────────────┤
│ PAGES            │ SIDEBAR (real width, real look)  │ SELECTED: Stock payments            │
│ [search pages…]  │ OVERVIEW                         │ Name  [Stock payments        ]      │
│                  │  ⠿ ▣ Dashboard                   │ Icon  [▣ hand-coins ▾]              │
│ Sales            │ PAYMENTS                    ⋯    │ Type  Folder · 2 pages              │
│  ⠿ Sales invoices│  ⠿ ▣ Stock payments  ▾      ⋯    │                                     │
│  ✓ Receivables   │     ⠿ ▣ Vendor payments          │ [Move to…] [Remove]                 │
│  ⠿ Sales rules NEW│    ⠿ ▣ Customer payments         │                                     │
│ Accounts         │  ⠿ ▣ Cash book                   │                                     │
│  …               │ ── drop line ──                  │                                     │
│ Hidden (2)       │ [+ Section]                      │                                     │
└──────────────────┴──────────────────────────────────┴─────────────────────────────────────┘
```

**Toolbar**
- "Editing" select: the company sidebar, then each role, marked "uses company sidebar" or "own sidebar". Choosing a role
  that has none shows the company sidebar read-only, with one button: **Customize for this role**.
- The status pill shows Draft · saved time, or "Live". Every change autosaves the draft to the server (debounced by 1 s).
  Users see nothing until **Publish**.
- Undo/redo (Ctrl+Z / Ctrl+Y) covers the whole editing session.
- **Preview as** a role or a user swaps the middle column for the real sidebar component, read-only, filtered exactly as
  that person would see it, with a switch for the collapsed icon rail. This answers "what will the cashier see?" before
  publishing.
- Publish first lists any problems and lets the admin fix them or publish anyway:
  - empty folders
  - sections that no role can see
  - duplicate names under one parent
  - new pages not yet placed

**Pages column (left)**
- Lists the catalog of the company's enabled modules, grouped by module, with search on top.
- Each row shows one of these states:
  - not placed: draggable
  - placed (✓, dimmed): clicking it scrolls to the page in the sidebar and flashes it
  - **New** (in the catalog but in neither the layout nor `hidden`)
- A "Hidden" group at the bottom holds pages hidden on purpose, each with "Show again".
- Clicking a page that is not placed opens a small "Add to…" menu of sections and folders, so a page can be added in one
  click without dragging.

**Sidebar column (middle)**
- Uses the real sidebar's width, fonts, icons and spacing, so what is built is what users get.
- Each row has a drag handle (⠿) and a ⋯ menu with these actions:
  - Rename (F2)
  - Change icon
  - Move up / Move down (Alt+↑ / Alt+↓)
  - Move to…
  - Move in / Move out (Alt+→ / Alt+←)
  - Hide from sidebar
  - Remove (Delete key; the page goes back to Pages)
- Removing a folder with pages in it asks first and names the count. Its pages go back to Pages; nothing is lost.
- **+ Section** at the bottom and **+ Folder** in a section's ⋯ menu create the item and open its name for typing right away.
- Double-click a name to rename it inline. Enter saves and Esc cancels.

**Properties column (right)**
- Shows the selected item:
  - its name
  - its icon picker: a popover with a searchable icon grid, from the registered menu icons only
  - for a page: the catalog name, the module and the permission needed, read-only, so the admin knows who can see it
  - "Reset name and icon"

**Drag and drop**
- Built with Angular CDK drag-drop, already a dependency. The tree is shown as **one flat list with a depth per row**
  (the pattern of VS Code, Notion and Linear). The pointer's sideways position while dragging decides the depth (indent
  or outdent). This is steadier than nested drop lists, and the depth limit is easy to enforce.
- While dragging:
  - A line shows where the item will land, indented to the target depth.
  - Hovering on a closed folder for 600 ms opens it.
  - The list scrolls near its edges.
  - Pressing Esc cancels the drag.
- A drop that breaks a rule shows the line in the destructive colour, with the reason next to it. The drop does nothing.
  Rules:
  - a folder may not go inside a folder
  - "Max 2 levels"
  - a page may be placed only once
- A drop moves the item over 150 ms. Respect `prefers-reduced-motion`: no movement, just the result.
- A toast confirms the change and offers "Undo", e.g. "Moved Receivables into Stock payments".
- Every drag action has the ⋯ menu or keyboard twin above, so the screen works with a keyboard alone and on touch
  (WCAG 2.5.7 dragging movements).

**Screen sizes**
- The designer needs at least 1024 px; below that it shows a short message and only Preview. Phones still get the
  designed sidebar in the app.

**Components (spartan only)**
- card
- scroll-area
- button
- input
- select
- dropdown-menu
- popover and command (Move to… and the icon picker)
- alert-dialog (remove folder, discard draft)
- tooltip (icon buttons, invalid drop reason)
- badge (New, Draft, Live)
- empty (no pages found)
- sonner (toasts)
- toggle (collapsed preview)
- CDK drag-drop for movement only

## Screen: user's Sidebar & access tab
This is not a second designer. It is a short list for one person:
- "Sidebar from" select (shown only when the user has more than one role).
- The role's sidebar, read-only, with an eye toggle per page to hide it for this user.
- "Add a page": opens a picker of pages this user may open that are not in the sidebar, then asks where to place them
  (a section or folder).
- Access: the role's permissions as a matrix. Each cell can be Inherited, Grant or Deny, and changed cells are marked.
- A summary line, e.g. "2 pages hidden · 1 added · 1 permission granted", and **Reset to role**.

## Platform screens
- **Sidebar templates**: a list with name, used by N companies and last edited, plus New, Duplicate and Delete (only when
  unused). Opens the same designer, showing every catalog page.
- **Tenant → Sidebar tab**: a read-only preview of the company sidebar, with:
  - **Apply template…**: copies the template into the company's draft. When the company already has a layout, it
    first warns that its current sidebar will be replaced.
  - **Edit**: opens the designer for this company.
  - the SIDEBAR_DESIGN switch lives on the Modules card as usual.

## Module and permissions
- Module `SIDEBAR_DESIGN` (depends on nothing).
  - Off: only the platform edits the company and role layouts. Users still get them.
  - Turning it off keeps every layout.
- `Menu.Design` (module SIDEBAR_DESIGN).
- Per-user sidebar changes use the existing `Users.Manage`; per-user Grant/Deny uses `Roles.Manage`.

## Build steps
1. **Catalog and server menu.**
   - `MenuCatalog.cs` holds today's pages.
   - `GET api/me/menu` uses the code default.
   - The frontend sidebar and search palette read `me.menu` instead of `TENANT_MENU`.
   - The sidebar must look exactly as it does today.
   - Tests: the catalog matches the routes; the resolve drops pages by module and by permission.
2. **Per-user permission overrides.**
   - The table and the effective-permission calculation everywhere permissions are checked.
   - The Access part of the user tab.
   - Tests: Grant opens an endpoint, Deny closes one, and a module that is off beats Grant.
3. **Company and role designer.**
   - The tables, draft/publish, autosave, undo, the three columns, drag and drop, the keyboard and ⋯ menu twins,
     Preview as, publish checks, and live updates.
4. **User sidebar changes**: hide and add, Sidebar from, Other pages.
5. **Platform templates** and the tenant Sidebar tab.

Each step is its own branch and can be released on its own. After step 1 nothing looks different to users.

## Done when
- A new company's sidebar is identical to today's.
- The admin drags Receivables into a new "Payments → Stock payments" folder and publishes. An open cashier session shows it
  within a second, without a reload.
- Dropping a folder into a folder, or anything below level 2, is refused, with the reason shown.
- Everything in the designer can be done without a mouse.
- Cashier Ali gets Receivables by a Grant and sees it under the folder chosen for him. Cashier Bilal, in the same role,
  does not. Ali's `GET api/sales/receivables` returns 200 and Bilal's returns 403.
- Hiding a page removes it from the sidebar, but a user with the permission still opens it from Ctrl+K.
- A new module's pages show for users under Other pages and in the designer as New, until they are placed.
- Applying a template to a company that already has a sidebar asks first.
- Two admins publishing the same layout: the second gets a clear "changed by someone else" message, not a silent
  overwrite.

## Built
- **Step 1 (2026-12-18, `feature/menu-catalog`).**
  - `Core/Navigation/MenuCatalog.cs` (pages with operations, `DefaultLayout`) and `MenuLayout.cs` (layout model, `MenuResolver`).
  - `me.menu` in `GET api/auth/me`. The client draws it, and `TENANT_MENU` and `filterMenu` are gone.
  - Tests: `MenuCatalogTests`, `MeMenuTests`.
- **Step 2 (2026-12-18, `feature/user-access-overrides`).**
  - `UserPermissionOverrides` table (RLS 015). `PermissionService` = roles ∪ Grant − Deny.
  - `GET/PUT api/users/{id}/access` and `GET api/access/catalog` (module → page → permissions; each permission listed under
    its home page).
  - Shared `app-access-tree`. The role editor uses it as checkboxes; the user page's "Access for this person" card uses it as
    "As role / Allow / Block". The old permission matrix was removed.
  - The sidebar shows item-shaped skeletons while the menu is on its way (switching organization).
- **Step 3 (2026-12-18, `feature/sidebar-designer`).**
  - Module `SIDEBAR_DESIGN` and permission `Menu.Design`. Page "Sidebar design" at `/app/settings/sidebar`.
  - `MenuLayouts` table (RLS 016): one company row and at most one per role. Draft and published JSON. `Version` guards
    concurrent saves (409 `menu_layout_changed`).
  - `MenuLayoutRules` checks a layout (names, icons, depth, duplicates). `MenuLayouts.ForUserAsync` picks the role's own
    sidebar, then the company's, then the default.
  - `api/menu`: catalog, layouts/{company|roleId} (get, draft, publish, discard), DELETE role layout, preview.
  - Publish raises `permissions.changed`, so open sessions re-read `/me`. Checked: the cashier's sidebar changed 1.2 s
    after Publish, with no reload.
  - Designer screen:
    - three columns (pages, sidebar, the selected item plus Preview as);
    - CDK drag and drop, with the sideways pointer choosing the level and the refusal reason shown in the placeholder;
    - drag a row back onto the pages list to remove it;
    - the ⋯ menu and keys (Alt+arrows, F2, Delete) as twins for every drag;
    - 1 s autosave, undo and redo, "Start from the default sidebar", and publish notes.
  - Tests: `MenuLayoutRulesTests`, `MenuDesignTests`, and the frontend `menu-tree.spec.ts`.
- **Step 4 (2026-12-18, `feature/user-sidebar`).**
  - `UserMenuSettings` table (RLS 017) stores "Sidebar from" (one of the person's roles) and only the differences:
    `{hide, add: [{key, under}]}`.
  - `UserMenuChanges.ApplyTo`: hidden pages leave the sidebar; added pages go to the end of their section or folder; a
    page whose place is gone falls to Other pages. `MenuLayouts.ForUserAsync` applies it, and so does the designer's
    "Preview as" a person.
  - `GET/PUT api/users/{id}/menu` (`Users.Manage`; the owner is refused). Removing a person removes their settings.
  - `/me` gains `menuHidden`: pages hidden from the sidebar that the person may open. The search palette lists them under
    "Not in the sidebar", so hiding never takes a page away.
  - User page card "Sidebar for this person": the role's sidebar with an eye per page, Add a page (with Where), Sidebar
    from (only with several roles), Save, Reset to role, and Undo changes. Checked: the cashier's sidebar lost a hidden page
    1 s after Save, with no reload; Ctrl+K still found it.
  - Tests: `UserMenuChangesTests`, `UserMenuTests`, and the frontend `user-menu.spec.ts`.
- **Step 5 (2026-12-18, `feature/sidebar-templates`).**
  - `MenuTemplates` table: global, platform only, no RLS. `MenuLayouts.FromTemplateId` records which template a company
    sidebar was copied from, so "used by" can be counted and a template in use cannot be deleted.
  - `MenuTemplateService` and `PlatformMenuController`:
    - list, create (empty, or a copy), rename and delete templates;
    - the designer's contract for a template, at `api/platform/menu-templates/{id}`: every catalog page, save with no
      publish step, and preview;
    - the same contract for one tenant's company sidebar, at `api/platform/tenants/{id}/menu`: summary, apply-template
      (into the draft), draft, publish, discard and preview. These run in that tenant's context, so RLS, live updates and
      the audit log behave as if the tenant's admin did it. SIDEBAR_DESIGN does not limit EAS staff.
  - One designer screen with a mode (`tenant`, `platform` or `template`) chosen by route data. Platform → Sidebar templates
    list (New, Open, Duplicate, Delete when unused). The tenant page has a Sidebar card: the live sidebar, Apply template
    (asks first when the company already has one), and Edit sidebar.
  - Tests: `MenuTemplateTests`. The platform screens were not checked in a browser: no platform login was available.
