import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { AuthApi } from './auth.api';
import { TokenResponse } from './auth.models';
import { RefreshCoordinator } from './refresh-coordinator';

const tokens: TokenResponse = { accessToken: 'new-access', expiresAt: '2030-01-01T00:00:00Z' };
const problem = (code: string) =>
  throwError(() => new HttpErrorResponse({ status: 401, error: { code, title: code } }));

function setup(responses: (() => Observable<TokenResponse>)[]) {
  const refresh = vi.fn(() => responses.shift()!());
  TestBed.configureTestingModule({ providers: [{ provide: AuthApi, useValue: { refresh } }] });
  return { coordinator: TestBed.inject(RefreshCoordinator), refresh };
}

describe('RefreshCoordinator', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('shares one refresh between concurrent callers (single-flight)', async () => {
    const { coordinator, refresh } = setup([() => of(tokens)]);
    const [a, b] = await Promise.all([coordinator.refresh(), coordinator.refresh()]);
    expect(a).toEqual(tokens);
    expect(b).toEqual(tokens);
    expect(refresh).toHaveBeenCalledTimes(1);
  });

  it('retries once after ~500 ms on refresh_race (another tab rotated first)', async () => {
    const { coordinator, refresh } = setup([() => problem('refresh_race'), () => of(tokens)]);
    const pending = coordinator.refresh();
    await vi.advanceTimersByTimeAsync(500);
    expect(await pending).toEqual(tokens);
    expect(refresh).toHaveBeenCalledTimes(2);
  });

  it('gives up (null) on any other failure, without retrying', async () => {
    const { coordinator, refresh } = setup([() => problem('token_reused')]);
    expect(await coordinator.refresh()).toBeNull();
    expect(refresh).toHaveBeenCalledTimes(1);
  });
});
