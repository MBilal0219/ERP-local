import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Paged } from '../../settings/data-access/settings.models';
import {
  CreateTenant, ModuleSwitch, OrganizationDetails, OrganizationRow, PlatformAuditRow, SaveOrganization, TenantDetails, TenantRow, UpdateTenant,
} from './platform.models';

/** EAS super-admin endpoints. Only platform sessions can call them (tenant tokens get 403). */
@Injectable({ providedIn: 'root' })
export class PlatformApi {
  private readonly http = inject(HttpClient);

  tenants(search = '', page = 1, pageSize = 50): Observable<Paged<TenantRow>> {
    const params = new HttpParams().set('search', search).set('page', page).set('pageSize', pageSize);
    return this.http.get<Paged<TenantRow>>('/api/platform/tenants', { params });
  }

  tenant(id: string): Observable<TenantDetails> {
    return this.http.get<TenantDetails>(`/api/platform/tenants/${id}`);
  }

  create(body: CreateTenant): Observable<TenantDetails> {
    return this.http.post<TenantDetails>('/api/platform/tenants', body);
  }

  update(id: string, body: UpdateTenant): Observable<TenantDetails> {
    return this.http.put<TenantDetails>(`/api/platform/tenants/${id}`, body);
  }

  /** Soft delete: members are locked out, the tenant leaves every list. */
  deleteTenant(id: string): Observable<void> {
    return this.http.delete<void>(`/api/platform/tenants/${id}`);
  }

  suspend(id: string, reason: string): Observable<TenantDetails> {
    return this.http.post<TenantDetails>(`/api/platform/tenants/${id}/suspend`, { reason });
  }

  reactivate(id: string): Observable<TenantDetails> {
    return this.http.post<TenantDetails>(`/api/platform/tenants/${id}/reactivate`, {});
  }

  resendOwnerInvite(id: string): Observable<void> {
    return this.http.post<void>(`/api/platform/tenants/${id}/owner/resend-invite`, {});
  }

  resetOwnerAccess(id: string): Observable<void> {
    return this.http.post<void>(`/api/platform/tenants/${id}/owner/reset-access`, {});
  }

  modules(tenantId: string): Observable<ModuleSwitch[]> {
    return this.http.get<ModuleSwitch[]>(`/api/platform/tenants/${tenantId}/modules`);
  }

  setModule(tenantId: string, code: string, enabled: boolean): Observable<ModuleSwitch[]> {
    return this.http.put<ModuleSwitch[]>(`/api/platform/tenants/${tenantId}/modules/${code}`, { enabled });
  }

  /** Universal (testing) tenant: every module now, and every new module at the next start. */
  setReceivesNewModules(tenantId: string, enabled: boolean): Observable<ModuleSwitch[]> {
    return this.http.put<ModuleSwitch[]>(`/api/platform/tenants/${tenantId}/receives-new-modules`, { enabled });
  }

  organizations(search = '', page = 1, pageSize = 500): Observable<Paged<OrganizationRow>> {
    const params = new HttpParams().set('search', search).set('page', page).set('pageSize', pageSize);
    return this.http.get<Paged<OrganizationRow>>('/api/platform/organizations', { params });
  }

  organization(id: string): Observable<OrganizationDetails> {
    return this.http.get<OrganizationDetails>(`/api/platform/organizations/${id}`);
  }

  createOrganization(body: Partial<SaveOrganization> & { name: string }): Observable<OrganizationDetails> {
    return this.http.post<OrganizationDetails>('/api/platform/organizations', body);
  }

  updateOrganization(id: string, body: SaveOrganization): Observable<OrganizationDetails> {
    return this.http.put<OrganizationDetails>(`/api/platform/organizations/${id}`, body);
  }

  /** Refused (409) while the organization still has tenants. */
  deleteOrganization(id: string): Observable<void> {
    return this.http.delete<void>(`/api/platform/organizations/${id}`);
  }

  audit(page = 1, pageSize = 50, tenantId?: string): Observable<Paged<PlatformAuditRow>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (tenantId) params = params.set('tenantId', tenantId);
    return this.http.get<Paged<PlatformAuditRow>>('/api/platform/audit', { params });
  }
}
