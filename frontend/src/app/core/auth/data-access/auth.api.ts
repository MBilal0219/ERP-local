import { HttpClient, HttpHeaders } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { InviteInfo, LoginResponse, MeResponse, TokenResponse } from './auth.models';

const BASE = '/api/auth';

/** Thin HTTP client for /api/auth. No state — see AuthStore. */
@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);

  login(email: string, password: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>(`${BASE}/login`, { email, password });
  }

  /** Uses the password-change token explicitly (M02 §6.7a). */
  firstPasswordChange(newPassword: string, changeToken: string): Observable<LoginResponse> {
    const headers = new HttpHeaders({ Authorization: `Bearer ${changeToken}` });
    return this.http.post<LoginResponse>(`${BASE}/password/first-change`, { newPassword }, { headers });
  }

  /** Uses the pre-auth token explicitly (the interceptor leaves explicit Authorization headers alone). */
  selectTenant(tenantId: string, preAuthToken: string): Observable<TokenResponse> {
    const headers = new HttpHeaders({ Authorization: `Bearer ${preAuthToken}` });
    return this.http.post<TokenResponse>(`${BASE}/select-tenant`, { tenantId }, { headers });
  }

  refresh(): Observable<TokenResponse> {
    return this.http.post<TokenResponse>(`${BASE}/refresh`, {});
  }

  switchTenant(tenantId: string): Observable<TokenResponse> {
    return this.http.post<TokenResponse>(`${BASE}/switch-tenant`, { tenantId });
  }

  me(): Observable<MeResponse> {
    return this.http.get<MeResponse>(`${BASE}/me`);
  }

  logout(all = false): Observable<void> {
    return this.http.post<void>(`${BASE}/${all ? 'logout-all' : 'logout'}`, {});
  }

  forgotPassword(email: string): Observable<unknown> {
    return this.http.post(`${BASE}/forgot-password`, { email });
  }

  resetPassword(email: string, token: string, newPassword: string): Observable<void> {
    return this.http.post<void>(`${BASE}/reset-password`, { email, token, newPassword });
  }

  getInvite(token: string): Observable<InviteInfo> {
    return this.http.get<InviteInfo>(`${BASE}/invite/${encodeURIComponent(token)}`);
  }

  acceptInvite(token: string, fullName: string, password: string): Observable<TokenResponse> {
    return this.http.post<TokenResponse>(`${BASE}/invite/accept`, { token, fullName, password });
  }

  acceptInviteExisting(token: string, password: string): Observable<TokenResponse> {
    return this.http.post<TokenResponse>(`${BASE}/invite/accept-existing`, { token, password });
  }
}
