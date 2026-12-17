import { MENU_ICONS } from './menu-icons';
import { activeMenuRoute, filterMenu, menuLeaves, PLATFORM_MENU, TENANT_MENU } from './menu.config';

describe('activeMenuRoute', () => {
  const at = (url: string) => activeMenuRoute(TENANT_MENU, url);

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

describe('menu structure', () => {
  const leaves = menuLeaves(TENANT_MENU);

  it('has each page once', () => {
    const routes = leaves.map((l) => l.route);
    expect(new Set(routes).size).toBe(routes.length);
  });

  it('lists up to six pages per section or sub-menu', () => {
    for (const group of TENANT_MENU) {
      expect(group.items.length).toBeLessThanOrEqual(6);
      for (const item of group.items) expect((item.children ?? []).length).toBeLessThanOrEqual(6);
    }
  });

  it('gives every item the sidebar shows its own icon', () => {
    const shown = TENANT_MENU.flatMap((g) => g.items.map((i) => i.icon));
    expect(new Set(shown).size).toBe(shown.length);
  });

  it('only names icons the sidebar provides', () => {
    const all = [...TENANT_MENU, ...PLATFORM_MENU].flatMap((g) => g.items.flatMap((i) => [i, ...(i.children ?? [])]));
    for (const item of all) expect(Object.keys(MENU_ICONS)).toContain(item.icon);
  });

  it('drops a sub-menu or section the session cannot see', () => {
    const visible = filterMenu(TENANT_MENU, (p) => !p || p === 'Vouchers.View');
    expect(visible.map((g) => g.label)).toEqual(['Overview', 'Accounts']);
    expect(visible[1].items.map((i) => i.label)).toEqual(['Transactions', 'Cash & bank']);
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
