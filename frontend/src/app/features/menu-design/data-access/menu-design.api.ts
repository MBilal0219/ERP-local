import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { MenuGroup } from '../../../core/layout/menu.config';
import { MenuDesignCatalog, MenuLayout, MenuLayoutState, MenuTemplateItem, TenantMenuSummary, UserMenu, UserMenuChanges } from './menu-design.models';

/** The designer's endpoints under one base: the company admin's `/api/menu`, or the platform's copies of the same contract. */
export class MenuDesignEndpoints {
  constructor(private readonly http: HttpClient, readonly base: string) {}

  catalog(): Observable<MenuDesignCatalog> {
    return this.http.get<MenuDesignCatalog>(`${this.base}/catalog`);
  }

  /** `scope` is 'company' or a role id. */
  layout(scope: string): Observable<MenuLayoutState> {
    return this.http.get<MenuLayoutState>(`${this.base}/layouts/${scope}`);
  }

  saveDraft(scope: string, layout: MenuLayout, version: number): Observable<MenuLayoutState> {
    return this.http.put<MenuLayoutState>(`${this.base}/layouts/${scope}/draft`, { layout, version });
  }

  publish(scope: string, version: number): Observable<MenuLayoutState> {
    return this.http.post<MenuLayoutState>(`${this.base}/layouts/${scope}/publish`, { version });
  }

  discard(scope: string, version: number): Observable<MenuLayoutState> {
    return this.http.post<MenuLayoutState>(`${this.base}/layouts/${scope}/discard`, { version });
  }

  useCompany(roleId: string): Observable<MenuLayoutState> {
    return this.http.delete<MenuLayoutState>(`${this.base}/layouts/${roleId}`);
  }

  preview(layout: MenuLayout, roleId: string | null, userId: string | null): Observable<MenuGroup[]> {
    return this.http.post<MenuGroup[]>(`${this.base}/preview`, { layout, roleId, userId });
  }
}

/** Where the designer is open: the company admin, EAS staff on one tenant, or a platform template. */
export type MenuDesignMode = 'tenant' | 'platform' | 'template';

@Injectable({ providedIn: 'root' })
export class MenuDesignApi {
  private readonly http = inject(HttpClient);

  endpoints(mode: MenuDesignMode, id?: string | null): MenuDesignEndpoints {
    const base = mode === 'tenant' ? '/api/menu' : mode === 'platform' ? `/api/platform/tenants/${id}/menu` : `/api/platform/menu-templates/${id}`;
    return new MenuDesignEndpoints(this.http, base);
  }

  userMenu(userId: string): Observable<UserMenu> {
    return this.http.get<UserMenu>(`/api/users/${userId}/menu`);
  }

  setUserMenu(userId: string, menuRoleId: string | null, changes: UserMenuChanges): Observable<UserMenu> {
    return this.http.put<UserMenu>(`/api/users/${userId}/menu`, { menuRoleId, ...changes });
  }

  // ── platform (ERP module 02b step 5) ──

  templates(): Observable<MenuTemplateItem[]> {
    return this.http.get<MenuTemplateItem[]>('/api/platform/menu-templates');
  }

  createTemplate(name: string, copyOf: string | null = null): Observable<MenuTemplateItem> {
    return this.http.post<MenuTemplateItem>('/api/platform/menu-templates', { name, copyOf });
  }

  renameTemplate(id: string, name: string): Observable<MenuTemplateItem> {
    return this.http.put<MenuTemplateItem>(`/api/platform/menu-templates/${id}`, { name });
  }

  deleteTemplate(id: string): Observable<void> {
    return this.http.delete<void>(`/api/platform/menu-templates/${id}`);
  }

  tenantMenu(tenantId: string): Observable<TenantMenuSummary> {
    return this.http.get<TenantMenuSummary>(`/api/platform/tenants/${tenantId}/menu`);
  }

  applyTemplate(tenantId: string, templateId: string): Observable<MenuLayoutState> {
    return this.http.post<MenuLayoutState>(`/api/platform/tenants/${tenantId}/menu/apply-template`, { templateId });
  }
}
