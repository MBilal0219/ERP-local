import { shouldToast } from './error-toast.interceptor';

describe('error toasts', () => {
  it('toast every failed change, but not a 401 (the auth interceptor handles it)', () => {
    expect(shouldToast('POST', 400)).toBe(true);
    expect(shouldToast('delete', 409)).toBe(true);
    expect(shouldToast('PUT', 500)).toBe(true);
    expect(shouldToast('PATCH', 0)).toBe(true);
    expect(shouldToast('POST', 401)).toBe(false);
  });

  it('toast a failed read only when the server is down, unreachable or refuses access', () => {
    expect(shouldToast('GET', 0)).toBe(true);
    expect(shouldToast('GET', 503)).toBe(true);
    expect(shouldToast('GET', 403)).toBe(true);
    expect(shouldToast('GET', 404)).toBe(false);
    expect(shouldToast('GET', 400)).toBe(false);
    expect(shouldToast('GET', 401)).toBe(false);
  });
});
