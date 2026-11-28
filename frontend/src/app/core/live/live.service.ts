import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import type { HubConnection } from '@microsoft/signalr';
import { filter, Observable, Subject } from 'rxjs';
import { AuthStore } from '../auth/data-access/auth.store';
import { LiveEvent, LiveState, LiveTopics, tokenSecondsLeft, topicMatches } from './live.models';

const HUB_URL = '/api/hubs/live';
const RETRY_MS = [0, 2_000, 5_000, 10_000, 30_000];
const REFRESH_BEFORE_EXPIRY_S = 30;

/**
 * Real-time updates (ERP module 01 §3): ONE SignalR connection per session (tenant or platform). Started after
 * sign-in, stopped on logout, restarted on tenant switch. The server picks the groups from the token — the client
 * never names a tenant or user. Pages use `on(topics)` (or `liveRefresh`) and re-fetch through the normal API.
 * The SignalR client is loaded lazily (dynamic import) so it stays out of the initial bundle.
 */
@Injectable({ providedIn: 'root' })
export class LiveService {
  private readonly store = inject(AuthStore);
  private readonly events = new Subject<LiveEvent>();
  private readonly _state = signal<LiveState>('idle');
  private connection: HubConnection | null = null;
  private key: string | null = null;
  private restartTimer: ReturnType<typeof setTimeout> | null = null;
  private failures = 0;

  readonly state = this._state.asReadonly();

  /** "user:tenant" or "user:platform" of the current session; null = no connection wanted (logged out). */
  private readonly target = computed(() => {
    const me = this.store.me();
    if (!me) return null;
    if (me.session.type === 'platform') return `${me.user.id}:platform`;
    return me.session.tenant ? `${me.user.id}:${me.session.tenant.id}` : null;
  });

  constructor() {
    effect(() => {
      const key = this.target();
      untracked(() => void this.switchTo(key));
    });
  }

  /** Events whose topic matches any pattern (plus `live.reconnected`, so pages catch up after a gap). */
  on(patterns: string | readonly string[]): Observable<LiveEvent> {
    const list = typeof patterns === 'string' ? [patterns] : patterns;
    return this.events.pipe(filter((e) => e.topic === LiveTopics.reconnected || list.some((p) => topicMatches(p, e.topic))));
  }

  private async switchTo(key: string | null): Promise<void> {
    if (key === this.key) return;
    await this.stop();
    this.key = key;
    if (key) await this.start(key);
  }

  private async start(key: string): Promise<void> {
    const { HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr');
    if (this.key !== key) return;   // logged out / switched while the client loaded
    const conn = new HubConnectionBuilder()
      .withUrl(HUB_URL, { accessTokenFactory: () => this.freshToken() })
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (c) => RETRY_MS[Math.min(c.previousRetryCount, RETRY_MS.length - 1)] })
      .configureLogging(LogLevel.Warning)
      .build();
    conn.on('live', (event: LiveEvent) => this.events.next(event));
    conn.onreconnecting(() => this.connection === conn && this._state.set('reconnecting'));
    conn.onreconnected(() => this.connection === conn && this.connected(true));
    conn.onclose(() => this.connection === conn && this.scheduleRestart(key));   // e.g. the server closed it at token expiry

    this.connection = conn;
    this._state.set(this.failures ? 'reconnecting' : 'connecting');
    try {
      await conn.start();
      if (this.connection === conn) this.connected(this.failures > 0);
    } catch {
      if (this.connection === conn) this.scheduleRestart(key);
    }
  }

  private connected(afterGap: boolean): void {
    this.failures = 0;
    this._state.set('live');
    if (afterGap) this.events.next({ topic: LiveTopics.reconnected, ids: [], at: new Date().toISOString() });
  }

  private scheduleRestart(key: string): void {
    this.failures++;
    this._state.set(this.failures > 2 ? 'offline' : 'reconnecting');
    const delay = RETRY_MS[Math.min(this.failures, RETRY_MS.length - 1)];
    this.clearTimer();
    this.restartTimer = setTimeout(() => {
      if (this.key !== key) return;
      this.connection = null;
      void this.start(key);
    }, delay);
  }

  private async stop(): Promise<void> {
    this.clearTimer();
    const conn = this.connection;
    this.connection = null;
    this.key = null;
    this.failures = 0;
    this._state.set('idle');
    await conn?.stop().catch(() => undefined);
  }

  private clearTimer(): void {
    if (this.restartTimer) clearTimeout(this.restartTimer);
    this.restartTimer = null;
  }

  /** The in-memory access token, refreshed first when it is about to expire (reconnects happen after idle time). */
  private async freshToken(): Promise<string> {
    const token = this.store.accessToken();
    if (token && tokenSecondsLeft(token) > REFRESH_BEFORE_EXPIRY_S) return token;
    await this.store.refresh().catch(() => false);
    return this.store.accessToken() ?? '';
  }
}
