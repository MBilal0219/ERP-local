import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type UnitGroup = 'Weight' | 'Volume' | 'Length' | 'Count';

export const UNIT_GROUPS: { value: UnitGroup; label: string; base: string }[] = [
  { value: 'Weight', label: 'Weight', base: 'gram' },
  { value: 'Volume', label: 'Volume (liquid)', base: 'millilitre' },
  { value: 'Length', label: 'Length', base: 'millimetre' },
  { value: 'Count', label: 'Count', base: 'piece' },
];

/** A unit of measure (api: Modules/Products/Units/UnitModels.cs). */
export interface MeasureUnit {
  id: string;
  group: UnitGroup;
  name: string;
  /** Short name printed on documents: KG, Pcs, Gross. */
  code: string;
  /** "1 code = defQty × defUnit". */
  defQty: number;
  defUnitId: string | null;
  defCode: string | null;
  /** How many of the group's smallest unit (baseCode) one of this unit holds; fixed when the unit was saved. */
  baseFactor: number;
  baseCode: string;
  /** "1 KG = 1000 Gram". */
  definition: string;
  /** The group's smallest unit: factor 1, never deleted or switched off. */
  isGroupBase: boolean;
  allowItemOverride: boolean;
  allowLineOverride: boolean;
  /** Seeded standard unit. */
  isSystem: boolean;
  sortOrder: number;
  isActive: boolean;
  /** Other units are defined by it: no delete, no group change. */
  used: boolean;
}

export interface SaveUnit {
  group: UnitGroup;
  name: string;
  code: string;
  defQty: number;
  defUnitId: string | null;
  allowItemOverride: boolean;
  allowLineOverride: boolean;
  sortOrder: number | null;
  isActive: boolean;
}

/** 1000 → "1,000"; 0.1215 → "0.1215" (no trailing zeros, up to 10 places). */
export function formatQty(value: number): string {
  return value.toLocaleString('en-US', { maximumFractionDigits: 10 });
}

@Injectable({ providedIn: 'root' })
export class UnitsApi {
  private readonly http = inject(HttpClient);

  list(): Observable<MeasureUnit[]> {
    return this.http.get<MeasureUnit[]>('/api/products/units');
  }

  create(body: SaveUnit): Observable<MeasureUnit> {
    return this.http.post<MeasureUnit>('/api/products/units', body);
  }

  update(id: string, body: SaveUnit): Observable<MeasureUnit> {
    return this.http.put<MeasureUnit>(`/api/products/units/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/units/${id}`);
  }
}
