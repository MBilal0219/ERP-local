import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AccessModule, AuditFilter, AuditRow, CreateUser, InviteUser, Paged, Role, SaveRole, UserAccess, UserRow,
} from './settings.models';

/** HTTP client for the tenant settings endpoints. The API enforces every permission; this is transport only. */
@Injectable({ providedIn: 'root' })
export class SettingsApi {
  private readonly http = inject(HttpClient);

  users(search = '', page = 1, pageSize = 500): Observable<Paged<UserRow>> {
    const params = new HttpParams().set('search', search).set('page', page).set('pageSize', pageSize);
    return this.http.get<Paged<UserRow>>('/api/users', { params });
  }

  user(id: string): Observable<UserRow> {
    return this.http.get<UserRow>(`/api/users/${id}`);
  }

  /** Removes the user from this organization (their login and audit history stay). */
  removeUser(id: string): Observable<void> {
    return this.http.delete<void>(`/api/users/${id}`);
  }

  invite(body: InviteUser): Observable<{ userId: string }> {
    return this.http.post<{ userId: string }>('/api/users/invite', body);
  }

  /** Creates the login with a password typed here; the user must change it at the first sign-in. */
  createUser(body: CreateUser): Observable<{ userId: string }> {
    return this.http.post<{ userId: string }>('/api/users', body);
  }

  setRoles(userId: string, roleIds: string[]): Observable<void> {
    return this.http.put<void>(`/api/users/${userId}/roles`, { roleIds });
  }

  deactivate(userId: string): Observable<void> {
    return this.http.post<void>(`/api/users/${userId}/deactivate`, {});
  }

  reactivate(userId: string): Observable<void> {
    return this.http.post<void>(`/api/users/${userId}/reactivate`, {});
  }

  resendInvite(userId: string): Observable<void> {
    return this.http.post<void>(`/api/users/${userId}/resend-invite`, {});
  }

  roles(): Observable<Role[]> {
    return this.http.get<Role[]>('/api/roles');
  }

  role(id: string): Observable<Role> {
    return this.http.get<Role>(`/api/roles/${id}`);
  }

  createRole(body: SaveRole): Observable<Role> {
    return this.http.post<Role>('/api/roles', body);
  }

  updateRole(id: string, body: SaveRole): Observable<Role> {
    return this.http.put<Role>(`/api/roles/${id}`, body);
  }

  deleteRole(id: string): Observable<void> {
    return this.http.delete<void>(`/api/roles/${id}`);
  }

  accessCatalog(): Observable<AccessModule[]> {
    return this.http.get<AccessModule[]>('/api/access/catalog');
  }

  userAccess(userId: string): Observable<UserAccess> {
    return this.http.get<UserAccess>(`/api/users/${userId}/access`);
  }

  setUserAccess(userId: string, grant: string[], deny: string[]): Observable<UserAccess> {
    return this.http.put<UserAccess>(`/api/users/${userId}/access`, { grant, deny });
  }

    audit(filter: AuditFilter): Observable<Paged<AuditRow>> {
    let params = new HttpParams().set('page', filter.page).set('pageSize', filter.pageSize);
    for (const key of ['userId', 'action', 'from', 'to', 'entityId'] as const) {
      const value = filter[key];
      if (value) params = params.set(key, value);
    }
    return this.http.get<Paged<AuditRow>>('/api/audit', { params });
  }
}
