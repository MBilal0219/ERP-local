import { MENU_ICONS } from './menu-icons';
import { activeMenuRoute, MenuGroup, menuLeaves, PLATFORM_MENU } from './menu.config';

/** A slice of the server's default sidebar (the catalog itself is tested in the API's MenuCatalogTests). */
const MENU: MenuGroup[] = [
  { label: 'Overview', items: [{ key: 'dashboard', label: 'Dashboard', icon: 'lucideLayoutDashboard', route: '/app', exact: true }] },
  { label: 'Purchasing', items: [{ key: 'purchasing.purchases', label: 'Purchases', icon: 'lucideShoppingCart', route: '/app/purchasing/purchases' }] },
  { label: 'Inventory', items: [{ key: 'stock.on-hand', label: 'Stock on hand', icon: 'lucideBoxes', route: '/app/stock/on-hand' }] },
  {
    label: 'Accounts',
    items: [
      {
        label: 'Chart of accounts', icon: 'lucideListTree', children: [
          { key: 'accounts.chart', label: 'Account tree', icon: 'lucideListTree', route: '/app/accounts/chart', children: null },
          { key: 'accounts.heads', label: 'Account heads', icon: 'lucideFolderTree', route: '/app/accounts/chart/heads', children: null },
        ],
      },
      {
        label: 'Transactions', icon: 'lucideReceiptText', children: [
          { key: 'accounts.vouchers', label: 'Vouchers', icon: 'lucideReceiptText', route: '/app/accounts/transactions/vouchers' },
          { key: 'accounts.ledger', label: 'Ledger', icon: 'lucideBookText', route: '/app/accounts/transactions/ledger' },
        ],
      },
      {
        label: 'Cash & bank', icon: 'lucideLandmark', children: [
          { key: 'accounts.cheques', label: 'Cheques', icon: 'lucideWallet', route: '/app/accounts/cash-bank/cheques' },
        ],
      },
      {
        label: 'Setup', icon: 'lucideSlidersHorizontal', children: [
          { key: 'accounts.levels', label: 'Hierarchy levels', icon: 'lucideLayers', route: '/app/accounts/setup/levels' },
        ],
      },
    ],
  },
  { label: 'Administration', items: [{ key: 'admin.users', label: 'Users', icon: 'lucideUsers', route: '/app/settings/users' }] },
];

describe('activeMenuRoute', () => {
  const at = (url: string) => activeMenuRoute(MENU, url);

  it('lights exactly one item: the closest route wins over its parent', () => {
    expect(at('/app/accounts/chart/heads')).toBe('/app/accounts/chart/heads');
    expect(at('/app/accounts/chart/heads/new')).toBe('/app/accounts/chart/heads');
    expect(at('/app/accounts/chart/7f3a')).toBe('/app/accounts/chart');
    expect(at('/app/accounts/setup/levels/new')).toBe('/app/accounts/setup/levels');
  });

  it('lights the list a detail or form page belongs to', () => {
    expect(at('/app/purchasing/purchases/new')).toBe('/app/purchasing/purchases');
    expect(at('/app/purchasing/purchases/9b1c/edit')).toBe('/app/purchasing/purchases');
    expect(at('/app/accounts/transactions/ledger/9b1c')).toBe('/app/accounts/transactions/ledger');
    expect(at('/app/accounts/cash-bank/cheques/9b1c')).toBe('/app/accounts/cash-bank/cheques');
    expect(at('/app/stock/on-hand/9b1c')).toBe('/app/stock/on-hand');
    expect(at('/app/settings/users/invite')).toBe('/app/settings/users');
  });

  it('ignores query strings and does not match partial segments', () => {
    expect(at('/app/accounts/transactions/vouchers?type=JV')).toBe('/app/accounts/transactions/vouchers');
    expect(at('/app/accounts/chart-x')).toBeNull();
  });

  it('keeps the exact dashboard from lighting up on other pages', () => {
    expect(at('/app')).toBe('/app');
    expect(at('/app/profile')).toBeNull();
  });
});

describe('platform menu', () => {
  it('only names icons the sidebar provides', () => {
    const all = PLATFORM_MENU.flatMap((g) => g.items.flatMap((i) => [i, ...(i.children ?? [])]));
    for (const item of all) expect(Object.keys(MENU_ICONS)).toContain(item.icon);
  });
});

describe('nested sub-menus (icon-mode flyouts go any depth)', () => {
  const deep = [{
    label: 'G',
    items: [{
      label: 'Parent', icon: 'x', children: [
        { label: 'Mid', icon: 'x', children: [{ label: 'Deep', icon: 'x', route: '/app/a/b/c' }] },
        { label: 'Leaf', icon: 'x', route: '/app/a' },
      ],
    }],
  }];

  it('finds leaves and the active route below the second level', () => {
    expect(menuLeaves(deep).map((i) => i.label)).toEqual(['Deep', 'Leaf']);
    expect(activeMenuRoute(deep, '/app/a/b/c/42')).toBe('/app/a/b/c');
  });
});
