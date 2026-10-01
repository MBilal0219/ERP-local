import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { problemCode } from '../../http/problem';
import { AuthApi } from './auth.api';
import { TokenResponse } from './auth.models';

const LOCK_NAME = 'eas-auth-refresh';
const RACE_RETRY_DELAY_MS = 500;

/**
 * Refresh-token rotation without false theft alarms (M02 §5, decision Q4):
 * - single-flight inside a tab: concurrent 401s share one refresh promise;
 * - serialized across tabs with the Web Locks API, so tabs never send the same cookie at once;
 * - on 401 "refresh_race" (another tab rotated first) wait ~500 ms and retry ONCE with the newer cookie.
 * Resolves null when the session is gone.
 */
@Injectable({ providedIn: 'root' })
export class RefreshCoordinator {
  private readonly api = inject(AuthApi);
  private inFlight: Promise<TokenResponse | null> | null = null;

  /** Code of the last failed refresh (e.g. "tenant_suspended"), so the login page can explain a lockout. */
  readonly lastFailure = signal<string | null>(null);

  refresh(): Promise<TokenResponse | null> {
    this.inFlight ??= this.runExclusive().finally(() => (this.inFlight = null));
    return this.inFlight;
  }

  private runExclusive(): Promise<TokenResponse | null> {
    const locks = typeof navigator !== 'undefined' ? navigator.locks : undefined;
    return locks ? locks.request(LOCK_NAME, () => this.refreshWithRaceRetry()) : this.refreshWithRaceRetry();
  }

  private async refreshWithRaceRetry(): Promise<TokenResponse | null> {
    try {
      return this.succeeded(await firstValueFrom(this.api.refresh()));
    } catch (error) {
      if (problemCode(error) !== 'refresh_race') return this.failed(error);
      await new Promise((resolve) => setTimeout(resolve, RACE_RETRY_DELAY_MS));
      try {
        return this.succeeded(await firstValueFrom(this.api.refresh()));
      } catch (retryError) {
        return this.failed(retryError);
      }
    }
  }

  private succeeded(tokens: TokenResponse): TokenResponse {
    this.lastFailure.set(null);
    return tokens;
  }

  private failed(error: unknown): null {
    this.lastFailure.set(problemCode(error));
    return null;
  }
}
