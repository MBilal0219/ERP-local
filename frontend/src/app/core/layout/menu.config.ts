/**
 * One sidebar item. Items with `children` render as spartan collapsible sub-menus (sidebar docs pattern).
 * Tenant items arrive from the server already filtered by permission and module; `permission` is for the platform menu.
 */
export interface MenuItem {
  /** Catalog page key (tenant menu); none on a folder. */
  key?: string | null;
  label: string;
  icon: string;
  route?: string | null;
  /** Exact route match for the active state (e.g. dashboards). */
  exact?: boolean | null;
  /** Non-navigation item (e.g. open the jobs dashboard). */
  action?: 'open-jobs' | null;
  permission?: string;
  children?: MenuItem[] | null;
}

export interface MenuGroup {
  label: string;
  /** The module's icon (designer and search); the sidebar keeps the group heading as plain small text. */
  icon?: string | null;
  items: MenuItem[];
}

/*
 * The tenant sidebar comes from the server, already filtered, inside /api/auth/me (`me.menu`, ERP module 02b): the page
 * catalog and the default layout live in the API's Core/Navigation/MenuCatalog.cs, and a designed layout replaces the
 * default there. Only the platform menu below stays in code.
 */
export const PLATFORM_MENU: MenuGroup[] = [
  {
    label: 'Overview',
    items: [{ label: 'Dashboard', icon: 'lucideLayoutDashboard', route: '/platform', exact: true }],
  },
  {
    label: 'Platform',
    items: [
      { label: 'Organizations', icon: 'lucideBriefcase', route: '/platform/organizations' },
      { label: 'Tenants', icon: 'lucideBuilding2', route: '/platform/tenants' },
      { label: 'Sidebar templates', icon: 'lucidePanelLeft', route: '/platform/sidebar-templates' },
      { label: 'Platform audit', icon: 'lucideScrollText', route: '/platform/audit' },
      { label: 'Backups', icon: 'lucideDatabaseBackup', route: '/platform/backups' },
      { label: 'Background jobs', icon: 'lucideServerCog', action: 'open-jobs' },
    ],
  },
];

/**
 * The one menu route the current page belongs to: the longest route that `path` equals or sits under.
 * Picking a single winner keeps two items from lighting up at once (/setup/control vs /setup/control/...).
 */
export function activeMenuRoute(groups: MenuGroup[], path: string): string | null {
  const url = path.split(/[?#;]/)[0].replace(/\/+$/, '') || '/';
  let best: string | null = null;
  for (const item of menuLeaves(groups)) {
    const route = item.route;
    if (!route) continue;
    const hit = item.exact ? url === route : url === route || url.startsWith(route + '/');
    if (hit && (!best || route.length > best.length)) best = route;
  }
  return best;
}

/** Flattened leaf items at any depth (for the active route, dashboard shortcuts and tests). */
export function menuLeaves(groups: MenuGroup[]): MenuItem[] {
  const leaves = (item: MenuItem): MenuItem[] => (item.children ? item.children.flatMap(leaves) : [item]);
  return groups.flatMap((g) => g.items.flatMap(leaves));
}

/** An organization the user can switch to (sidebar header). */
export interface TenantChoice {
  tenantId: string;
  name: string;
}
