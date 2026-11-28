import { landingUrl, safeReturnUrl } from './navigation';

describe('safeReturnUrl', () => {
  it('accepts in-app relative paths', () => {
    expect(safeReturnUrl('/app/units?page=2')).toBe('/app/units?page=2');
  });

  it.each(['https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)', '', null, undefined])(
    'rejects %s (no open redirect)',
    (url) => expect(safeReturnUrl(url)).toBeNull(),
  );
});

describe('landingUrl', () => {
  it('sends tenant sessions home or to the requested tenant page', () => {
    expect(landingUrl(false)).toBe('/app');
    expect(landingUrl(false, '/app/units')).toBe('/app/units');
  });

  it('never mixes platform and tenant areas', () => {
    expect(landingUrl(false, '/platform/tenants')).toBe('/app');
    expect(landingUrl(true, '/app/units')).toBe('/platform');
    expect(landingUrl(true, '/platform/tenants')).toBe('/platform/tenants');
  });
});
