import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type DeviceKind = 'desktop' | 'mobile' | 'tablet' | 'unknown';

/** One device signed in to my account (GET /api/auth/sessions, M02 §6.5a). */
export interface AccountSession {
  id: string;
  current: boolean;
  kind: DeviceKind;
  browser: string | null;
  os: string | null;
  ip: string | null;
  /** Same network as the server. */
  local: boolean;
  /** Organization name, or "EAS Platform". */
  workspace: string;
  createdAt: string;
  lastSeenAt: string;
}

/** My own account: sessions on every device. Only ever the caller's own data. */
@Injectable({ providedIn: 'root' })
export class AccountApi {
  private readonly http = inject(HttpClient);

  sessions(): Observable<AccountSession[]> {
    return this.http.get<AccountSession[]>('/api/auth/sessions');
  }

  /** Signs one other device out at once. */
  revoke(id: string): Observable<void> {
    return this.http.delete<void>(`/api/auth/sessions/${id}`);
  }

  /** Signs every other device out; this one stays signed in. */
  revokeOthers(): Observable<{ revoked: number }> {
    return this.http.post<{ revoked: number }>('/api/auth/sessions/revoke-others', {});
  }
}

/** "Chrome on Windows", "Safari", "Windows" or "Unknown device". Product names are never translated. */
export function deviceTitle(session: Pick<AccountSession, 'browser' | 'os'>): string {
  const { browser, os } = session;
  if (browser && os) return `${browser} on ${os}`;
  return browser ?? os ?? 'Unknown device';
}
