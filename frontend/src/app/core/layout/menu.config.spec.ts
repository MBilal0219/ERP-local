import { activeMenuRoute, TENANT_MENU } from './menu.config';

describe('activeMenuRoute', () => {
  const at = (url: string) => activeMenuRoute(TENANT_MENU, url);

  it('lights exactly one item: the closest route wins over its parent', () => {
    expect(at('/app/accounts/chart/heads')).toBe('/app/accounts/chart/heads');
    expect(at('/app/accounts/chart/heads/new')).toBe('/app/accounts/chart/heads');
    expect(at('/app/accounts/chart/7f3a')).toBe('/app/accounts/chart');
    expect(at('/app/accounts/setup/levels/new')).toBe('/app/accounts/setup/levels');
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
