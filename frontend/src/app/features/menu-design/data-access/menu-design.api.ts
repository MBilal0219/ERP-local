import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { MenuGroup } from '../../../core/layout/menu.config';
import { MenuDesignCatalog, MenuLayout, MenuLayoutState, UserMenu, UserMenuChanges } from './menu-design.models';

/** `scope` is 'company' or a role id. */
@Injectable({ providedIn: 'root' })
export class MenuDesignApi {
  private readonly http = inject(HttpClient);

  catalog(): Observable<MenuDesignCatalog> {
    return this.http.get<MenuDesignCatalog>('/api/menu/catalog');
  }

  layout(scope: string): Observable<MenuLayoutState> {
    return this.http.get<MenuLayoutState>(`/api/menu/layouts/${scope}`);
  }

  saveDraft(scope: string, layout: MenuLayout, version: number): Observable<MenuLayoutState> {
    return this.http.put<MenuLayoutState>(`/api/menu/layouts/${scope}/draft`, { layout, version });
  }

  publish(scope: string, version: number): Observable<MenuLayoutState> {
    return this.http.post<MenuLayoutState>(`/api/menu/layouts/${scope}/publish`, { version });
  }

  discard(scope: string, version: number): Observable<MenuLayoutState> {
    return this.http.post<MenuLayoutState>(`/api/menu/layouts/${scope}/discard`, { version });
  }

  useCompany(roleId: string): Observable<MenuLayoutState> {
    return this.http.delete<MenuLayoutState>(`/api/menu/layouts/${roleId}`);
  }

  preview(layout: MenuLayout, roleId: string | null, userId: string | null): Observable<MenuGroup[]> {
    return this.http.post<MenuGroup[]>('/api/menu/preview', { layout, roleId, userId });
  }

  userMenu(userId: string): Observable<UserMenu> {
    return this.http.get<UserMenu>(`/api/users/${userId}/menu`);
  }

  setUserMenu(userId: string, menuRoleId: string | null, changes: UserMenuChanges): Observable<UserMenu> {
    return this.http.put<UserMenu>(`/api/users/${userId}/menu`, { menuRoleId, ...changes });
  }
}
