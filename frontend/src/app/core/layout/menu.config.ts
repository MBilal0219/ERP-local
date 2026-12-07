import { Permissions } from '../permissions/permissions';

/**
 * M00 §7 menu. Items with `children` render as spartan collapsible sub-menus (sidebar docs pattern).
 * `permission` hides an item (or child) when the session lacks it — UX only.
 */
export interface MenuItem {
  label: string;
  icon: string;
  route?: string;
  /** Exact route match for the active state (e.g. dashboards). */
  exact?: boolean;
  /** Non-navigation item (e.g. open the jobs dashboard). */
  action?: 'open-jobs';
  permission?: string;
  children?: MenuItem[];
}

export interface MenuGroup {
  label: string;
  items: MenuItem[];
}

export const TENANT_MENU: MenuGroup[] = [
  {
    label: 'Overview',
    items: [{ label: 'Dashboard', icon: 'lucideLayoutDashboard', route: '/app', exact: true }],
  },
  {
    // Visible only with the ACCOUNTS module on: its permissions do not exist otherwise.
    label: 'Accounts',
    items: [
      { label: 'Chart of accounts', icon: 'lucideListTree', route: '/app/accounts/chart', permission: Permissions.Accounts.View },
      { label: 'Account heads', icon: 'lucideFolderTree', route: '/app/accounts/heads', permission: Permissions.Accounts.View },
      { label: 'Sub accounts', icon: 'lucideFileText', route: '/app/accounts/sub-accounts', permission: Permissions.Accounts.View },
      { label: 'Parties', icon: 'lucideContact', route: '/app/accounts/parties', permission: Permissions.Parties.View },
      { label: 'Vouchers', icon: 'lucideReceiptText', route: '/app/accounts/vouchers', permission: Permissions.Vouchers.View },
      {
        label: 'Reports',
        icon: 'lucideChartLine',
        children: [
          { label: 'Ledger', icon: 'lucideScrollText', route: '/app/accounts/ledger', permission: Permissions.AccountReports.View },
          { label: 'Trial balance', icon: 'lucideScrollText', route: '/app/accounts/reports/trial-balance', permission: Permissions.AccountReports.View },
          { label: 'Profit and loss', icon: 'lucideScrollText', route: '/app/accounts/reports/profit-and-loss', permission: Permissions.AccountReports.View },
          { label: 'Balance sheet', icon: 'lucideScrollText', route: '/app/accounts/reports/balance-sheet', permission: Permissions.AccountReports.View },
        ],
      },
      {
        label: 'Accounts setup',
        icon: 'lucideSlidersHorizontal',
        children: [
          { label: 'Financial years', icon: 'lucideCalendar', route: '/app/accounts/fiscal-years', permission: Permissions.Accounts.View },
          { label: 'Account mappings', icon: 'lucideWaypoints', route: '/app/accounts/mappings', permission: Permissions.Accounts.View },
          { label: 'Account control', icon: 'lucideShieldCheck', route: '/app/accounts/control', permission: Permissions.Accounts.View },
          { label: 'Structure designer', icon: 'lucideNetwork', route: '/app/accounts/control/designer', permission: Permissions.Accounts.View },
          { label: 'Hierarchy levels', icon: 'lucideLayers', route: '/app/accounts/control/levels', permission: Permissions.Accounts.View },
          { label: 'Types & currencies', icon: 'lucideTags', route: '/app/accounts/control/masters', permission: Permissions.Accounts.View },
        ],
      },
    ],
  },
  {
    // Visible only with the PROPERTY module on: its permissions do not exist otherwise.
    label: 'Property',
    items: [{ label: 'Plazas & shops', icon: 'lucideBuilding2', route: '/app/plazas', permission: Permissions.Plazas.View }],
  },
  {
    label: 'Administration',
    items: [
      {
        label: 'Settings',
        icon: 'lucideSettings',
        children: [
          { label: 'Users', icon: 'lucideUsers', route: '/app/settings/users', permission: Permissions.Users.View },
          { label: 'Roles', icon: 'lucideShieldCheck', route: '/app/settings/roles', permission: Permissions.Roles.View },
          { label: 'Branches', icon: 'lucideStore', route: '/app/settings/branches', permission: Permissions.Branches.View },
          { label: 'Audit log', icon: 'lucideScrollText', route: '/app/settings/audit', permission: Permissions.Audit.View },
        ],
      },
    ],
  },
];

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
      { label: 'Platform audit', icon: 'lucideScrollText', route: '/platform/audit' },
      { label: 'Background jobs', icon: 'lucideServerCog', action: 'open-jobs' },
    ],
  },
];

/** Keeps items (and children) the session may see; drops empty parents and groups. */
export function filterMenu(groups: MenuGroup[], allowed: (permission?: string) => boolean): MenuGroup[] {
  const visible = (item: MenuItem): MenuItem | null => {
    if (!allowed(item.permission)) return null;
    if (!item.children) return item;
    const children = item.children.map(visible).filter((c): c is MenuItem => c !== null);
    return children.length ? { ...item, children } : null;
  };
  return groups
    .map((g) => ({ ...g, items: g.items.map(visible).filter((i): i is MenuItem => i !== null) }))
    .filter((g) => g.items.length > 0);
}

/** Flattened leaf items (for dashboard shortcuts and tests). */
export function menuLeaves(groups: MenuGroup[]): MenuItem[] {
  return groups.flatMap((g) => g.items.flatMap((i) => i.children ?? [i]));
}

/** An organization the user can switch to (sidebar header). */
export interface TenantChoice {
  tenantId: string;
  name: string;
}
