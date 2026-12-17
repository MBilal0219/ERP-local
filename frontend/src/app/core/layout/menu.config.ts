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
    // Each parent is one part of the work and owns one URL segment: /app/accounts/<chart|transactions|reports|setup>/...
    label: 'Accounts',
    items: [
      {
        label: 'Chart of accounts',
        icon: 'lucideListTree',
        children: [
          { label: 'Account tree', icon: 'lucideListTree', route: '/app/accounts/chart', permission: Permissions.Accounts.View },
          { label: 'Account heads', icon: 'lucideFolderTree', route: '/app/accounts/chart/heads', permission: Permissions.Accounts.View },
          { label: 'Sub accounts', icon: 'lucideFileText', route: '/app/accounts/chart/sub-accounts', permission: Permissions.Accounts.View },
          { label: 'Parties', icon: 'lucideContact', route: '/app/accounts/chart/parties', permission: Permissions.Parties.View },
        ],
      },
      {
        label: 'Transactions',
        icon: 'lucideReceiptText',
        children: [
          { label: 'Vouchers', icon: 'lucideReceiptText', route: '/app/accounts/transactions/vouchers', permission: Permissions.Vouchers.View },
          { label: 'Ledger', icon: 'lucideScrollText', route: '/app/accounts/transactions/ledger', permission: Permissions.AccountReports.View },
        ],
      },
      {
        // Module 04: cash boxes, bank accounts and the cheque register.
        label: 'Cash & bank',
        icon: 'lucideLandmark',
        children: [
          { label: 'Cash & bank accounts', icon: 'lucideLandmark', route: '/app/accounts/cash-bank', permission: Permissions.Accounts.View },
          { label: 'Cheques', icon: 'lucideWallet', route: '/app/accounts/cash-bank/cheques', permission: Permissions.Vouchers.View },
          { label: 'Cash & bank book', icon: 'lucideBookOpen', route: '/app/accounts/cash-bank/book', permission: Permissions.AccountReports.View },
        ],
      },
      {
        label: 'Reports',
        icon: 'lucideChartLine',
        children: [
          { label: 'Trial balance', icon: 'lucideScrollText', route: '/app/accounts/reports/trial-balance', permission: Permissions.AccountReports.View },
          { label: 'Profit and loss', icon: 'lucideScrollText', route: '/app/accounts/reports/profit-and-loss', permission: Permissions.AccountReports.View },
          { label: 'Balance sheet', icon: 'lucideScrollText', route: '/app/accounts/reports/balance-sheet', permission: Permissions.AccountReports.View },
        ],
      },
      {
        // In the order a new company is set up.
        label: 'Accounts setup',
        icon: 'lucideSlidersHorizontal',
        children: [
          { label: 'Financial years', icon: 'lucideCalendar', route: '/app/accounts/setup/financial-years', permission: Permissions.Accounts.View },
          { label: 'Types & currencies', icon: 'lucideTags', route: '/app/accounts/setup/types-currencies', permission: Permissions.Accounts.View },
          { label: 'Hierarchy levels', icon: 'lucideLayers', route: '/app/accounts/setup/levels', permission: Permissions.Accounts.View },
          { label: 'Structure designer', icon: 'lucideNetwork', route: '/app/accounts/setup/designer', permission: Permissions.Accounts.View },
          { label: 'Account control', icon: 'lucideShieldCheck', route: '/app/accounts/setup/control', permission: Permissions.Accounts.View },
          { label: 'Account mappings', icon: 'lucideWaypoints', route: '/app/accounts/setup/mappings', permission: Permissions.Accounts.View },
        ],
      },
    ],
  },
  {
    // Visible only with the PRODUCTS module on (modules 05–06).
    label: 'Products',
    items: [
      { label: 'Products', icon: 'lucidePackage', route: '/app/products/items', permission: Permissions.Products.View },
      { label: 'Categories & families', icon: 'lucideShapes', route: '/app/products/catalog', permission: Permissions.Products.View },
      { label: 'Units of measure', icon: 'lucideRuler', route: '/app/products/units', permission: Permissions.Products.View },
    ],
  },
  {
    // Visible only with the STOCK module on (module 07).
    label: 'Stock',
    items: [
      { label: 'Stock on hand', icon: 'lucideBoxes', route: '/app/stock/on-hand', permission: Permissions.Stock.View },
      { label: 'Stock documents', icon: 'lucideClipboardList', route: '/app/stock/documents', permission: Permissions.Stock.View },
      { label: 'Stores', icon: 'lucideWarehouse', route: '/app/stock/stores', permission: Permissions.Stock.View },
    ],
  },
  {
    // Visible only with the PURCHASING module on (module 08).
    label: 'Purchasing',
    items: [
      { label: 'Purchases', icon: 'lucideShoppingCart', route: '/app/purchasing/purchases', permission: Permissions.Purchases.View },
      { label: 'Payables', icon: 'lucideScale', route: '/app/purchasing/payables', permission: Permissions.Purchases.View },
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
          { label: 'Series setup', icon: 'lucideHash', route: '/app/settings/numbering', permission: Permissions.Settings.Manage },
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

/** Flattened leaf items (for dashboard shortcuts and tests). */
export function menuLeaves(groups: MenuGroup[]): MenuItem[] {
  return groups.flatMap((g) => g.items.flatMap((i) => i.children ?? [i]));
}

/** An organization the user can switch to (sidebar header). */
export interface TenantChoice {
  tenantId: string;
  name: string;
}
