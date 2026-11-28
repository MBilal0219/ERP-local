import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Plaza, PropertySummary, SavePlaza, SaveUnit, Unit } from './plazas.models';

/** Plazas and their shops / units of the current tenant. The API enforces Plazas.View / Plazas.Manage. */
@Injectable({ providedIn: 'root' })
export class PlazasApi {
  private readonly http = inject(HttpClient);

  plazas(): Observable<Plaza[]> {
    return this.http.get<Plaza[]>('/api/plazas');
  }

  summary(): Observable<PropertySummary> {
    return this.http.get<PropertySummary>('/api/plazas/summary');
  }

  plaza(id: string): Observable<Plaza> {
    return this.http.get<Plaza>(`/api/plazas/${id}`);
  }

  createPlaza(body: SavePlaza): Observable<Plaza> {
    return this.http.post<Plaza>('/api/plazas', body);
  }

  updatePlaza(id: string, body: SavePlaza): Observable<Plaza> {
    return this.http.put<Plaza>(`/api/plazas/${id}`, body);
  }

  /** Refused (409) while the plaza still has shops / units. */
  deletePlaza(id: string): Observable<void> {
    return this.http.delete<void>(`/api/plazas/${id}`);
  }

  units(plazaId: string): Observable<Unit[]> {
    return this.http.get<Unit[]>(`/api/plazas/${plazaId}/units`);
  }

  unit(id: string): Observable<Unit> {
    return this.http.get<Unit>(`/api/units/${id}`);
  }

  createUnit(plazaId: string, body: SaveUnit): Observable<Unit> {
    return this.http.post<Unit>(`/api/plazas/${plazaId}/units`, body);
  }

  updateUnit(id: string, body: SaveUnit): Observable<Unit> {
    return this.http.put<Unit>(`/api/units/${id}`, body);
  }

  deleteUnit(id: string): Observable<void> {
    return this.http.delete<void>(`/api/units/${id}`);
  }
}
