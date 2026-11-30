import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from './auth.api';
import { LoginOutcome, LoginResponse, MeResponse, PendingSelection, TokenResponse } from './auth.models';
import { RefreshCoordinator } from './refresh-coordinator';

const CHANNEL = 'eas-auth';

/**
 * Auth state (signals). The access token lives ONLY in memory here — never in
 * localStorage/sessionStorage (M02 §8). The refresh token is an httpOnly cookie the app never sees.
 */
@Injectable({ providedIn: 'root' })
export class AuthStore {
  private readonly api = inject(AuthApi);
  private readonly refresher = inject(RefreshCoordinator);
  private readonly channel = typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel(CHANNEL) : null;

  private readonly _accessToken = signal<string | null>(null);
  private readonly _me = signal<MeResponse | null>(null);
  /** Forced password change after login: the short-lived token, in memory only. */
  private readonly _changeToken = signal<string | null>(null);
  private readonly _pending = signal<PendingSelection | null>(null);

  readonly accessToken = this._accessToken.asReadonly();
  readonly me = this._me.asReadonly();
  readonly pendingSelection = this._pending.asReadonly();
  readonly passwordChangePending = computed(() => this._changeToken() !== null);
  readonly isAuthenticated = computed(() => this._me() !== null);
  readonly session = computed(() => this._me()?.session ?? null);
  readonly isPlatform = computed(() => this.session()?.type === 'platform');
  readonly permissions = computed(() => this._me()?.permissions ?? []);
  /** "tenant_suspended" / "membership_inactive" when the last refresh failed because of a lockout. */
  readonly lockoutReason = computed(() => {
    const code = this.refresher.lastFailure();
    return code === 'tenant_suspended' || code === 'membership_inactive' ? code : null;
  });

  /** Another tab logged out → drop our in-memory session too. */
  readonly remoteLogout = signal(0);

  constructor() {
    this.channel?.addEventListener('message', (event: MessageEvent<{ type: string }>) => {
      if (event.data?.type === 'logout') {
        this.clear();
        this.remoteLogout.update((n) => n + 1);
      }
    });
  }

  async login(email: string, password: string): Promise<LoginOutcome> {
    return this.enter(await firstValueFrom(this.api.login(email, password)));
  }

  /** The user's own first password replaces the one an administrator typed; then signs in like a login. */
  async firstPasswordChange(newPassword: string): Promise<LoginOutcome> {
    const token = this._changeToken();
    if (!token) throw new Error('No password change in progress.');
    const result = await firstValueFrom(this.api.firstPasswordChange(newPassword, token));
    this._changeToken.set(null);
    return this.enter(result);
  }

  private async enter(result: LoginResponse): Promise<LoginOutcome> {
    if (result.requiresPasswordChange) {
      this._changeToken.set(result.changeToken);
      return 'change-password';
    }
    if (result.requiresTenantSelection) {
      this._pending.set({ tenants: result.tenants ?? [], preAuthToken: result.preAuthToken!, expiresAt: result.preAuthExpiresAt! });
      return 'select-tenant';
    }
    await this.startSession({ accessToken: result.accessToken!, expiresAt: result.expiresAt! });
    return 'signed-in';
  }

  async selectTenant(tenantId: string): Promise<void> {
    const pending = this._pending();
    if (!pending) throw new Error('No tenant selection in progress.');
    await this.startSession(await firstValueFrom(this.api.selectTenant(tenantId, pending.preAuthToken)));
  }

  async switchTenant(tenantId: string): Promise<void> {
    await this.startSession(await firstValueFrom(this.api.switchTenant(tenantId)));
  }

  async acceptInvite(token: string, fullName: string, password: string): Promise<void> {
    await this.startSession(await firstValueFrom(this.api.acceptInvite(token, fullName, password)));
  }

  async acceptInviteExisting(token: string, password: string): Promise<void> {
    await this.startSession(await firstValueFrom(this.api.acceptInviteExisting(token, password)));
  }

  /** Rotates the refresh cookie and stores the new access token. False when the session is gone. */
  async refresh(): Promise<boolean> {
    const tokens = await this.refresher.refresh();
    if (!tokens) return false;
    this._accessToken.set(tokens.accessToken);
    return true;
  }

  /** App start: silently restore a session from the refresh cookie (refresh → me). */
  async restore(): Promise<void> {
    try {
      if (await this.refresh()) await this.loadMe();
    } catch {
      this.clear();
    }
  }

  async loadMe(): Promise<void> {
    this._me.set(await firstValueFrom(this.api.me()));
  }

  async logout(everywhere = false): Promise<void> {
    try {
      await firstValueFrom(this.api.logout(everywhere));
    } finally {
      this.clear();
      this.channel?.postMessage({ type: 'logout' });
    }
  }

  clear(): void {
    this._accessToken.set(null);
    this._me.set(null);
    this._pending.set(null);
    this._changeToken.set(null);
  }

  private async startSession(tokens: TokenResponse): Promise<void> {
    this._pending.set(null);
    this._accessToken.set(tokens.accessToken);
    await this.loadMe();
  }
}
