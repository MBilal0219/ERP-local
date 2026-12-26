import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

/** api: Core/Products/MeasurementEntities.cs MeasureMode. */
export type MeasureMode = 'Single' | 'Dual' | 'Structured';

export const MEASURE_MODES: { value: MeasureMode; label: string; hint: string }[] = [
  { value: 'Single', label: 'Single unit', hint: 'One unit: bought, kept and sold in it (Pcs, KG).' },
  { value: 'Dual', label: 'Dual input', hint: 'Each line types a count and a size: 20 than × 70 gaz = 1,400 gaz. Stock and rates are in the size unit.' },
  { value: 'Structured', label: 'Structured levels', hint: 'Fixed levels from the largest down to the base unit: 1 carton = 12 box, 1 box = 10 pcs.' },
];

/** One level, top first; the last is the base (stock) unit. unitId null: a name that becomes the product's own packing. */
export interface MeasureLevel {
  caption: string;
  unitId: string | null;
  unitCode: string | null;
  /** Structured: how many of the next level one holds. Dual count: its usual size. */
  qty: number | null;
  isRateUnit: boolean;
  allowTransaction: boolean;
}

/** api: Modules/Products/Measurements/MeasureCombinationModels.cs. */
export interface MeasureCombination {
  id: string;
  name: string;
  key: string;
  description: string | null;
  mode: MeasureMode;
  isDefault: boolean;
  isActive: boolean;
  productCount: number;
  baseUnitId: string;
  /** "1 Carton = 12 Box · 1 Box = 10 Pcs". */
  summary: string;
  levels: MeasureLevel[];
}

export interface SaveMeasureCombination {
  name: string;
  key: string;
  description: string | null;
  mode: MeasureMode;
  isDefault: boolean;
  isActive: boolean;
  levels: { caption: string; unitId: string | null; qty: number | null; isRateUnit: boolean; allowTransaction: boolean }[];
}

/** A unit row a template gives a product (the shape of the product form's unit grid, without its keys and prices). */
export interface PlannedProductUnit {
  kind: 'Standard' | 'Pack';
  unitId: string;
  packName: string;
  defQty: number | null;
  defRef: string;
  allowLineOverride: boolean;
  isActive: boolean;
  isRateUnit: boolean;
}

/**
 * The units a product gets from a template. Single: just the base. Dual: the count as a packing whose size each line types.
 * Structured: the levels above the base, nearest first (a packing is defined by a level listed before it): a named level is
 * the product's packing ("1 Carton = 12 Box"), a unit-of-measure level gets its own factor to the base ("1 Dozen = 10 Pcs").
 */
export function planFromTemplate(c: Pick<MeasureCombination, 'mode' | 'levels'>): { baseUnitId: string; rows: PlannedProductUnit[]; baseIsRate: boolean } {
  const levels = c.levels;
  const base = levels[levels.length - 1];
  const baseRef = `U:${base.unitId}`;
  const rows: PlannedProductUnit[] = [];
  if (c.mode === 'Dual') {
    const count = levels[0];
    rows.push({ kind: 'Pack', unitId: '', packName: count.caption, defQty: count.qty, defRef: baseRef, allowLineOverride: true, isActive: count.allowTransaction, isRateUnit: count.isRateUnit });
  } else if (c.mode === 'Structured') {
    let toBase = 1;
    for (let i = levels.length - 2; i >= 0; i--) {
      const level = levels[i];
      const below = levels[i + 1];
      toBase = Math.round(toBase * (level.qty ?? 0) * 1e10) / 1e10;
      rows.push(level.unitId
        ? { kind: 'Standard', unitId: level.unitId, packName: '', defQty: toBase, defRef: baseRef, allowLineOverride: false, isActive: level.allowTransaction, isRateUnit: level.isRateUnit }
        : {
          kind: 'Pack', unitId: '', packName: level.caption, defQty: level.qty, defRef: below.unitId ? `U:${below.unitId}` : `P:${below.caption}`,
          allowLineOverride: false, isActive: level.allowTransaction, isRateUnit: level.isRateUnit,
        });
    }
  }
  return { baseUnitId: base.unitId ?? '', rows, baseIsRate: base.isRateUnit || !rows.some((r) => r.isRateUnit) };
}

@Injectable({ providedIn: 'root' })
export class MeasurementsApi {
  private readonly http = inject(HttpClient);

  list(): Observable<MeasureCombination[]> {
    return this.http.get<MeasureCombination[]>('/api/products/measurements');
  }

  create(body: SaveMeasureCombination): Observable<MeasureCombination> {
    return this.http.post<MeasureCombination>('/api/products/measurements', body);
  }

  update(id: string, body: SaveMeasureCombination): Observable<MeasureCombination> {
    return this.http.put<MeasureCombination>(`/api/products/measurements/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/measurements/${id}`);
  }
}
