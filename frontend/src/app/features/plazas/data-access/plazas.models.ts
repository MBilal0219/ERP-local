import { BadgeCellValue } from '../../../shared/components/data-grid/cells/badge-cell';

/** Contracts of /api/plazas and /api/units (M04). */

export type UnitType = 'Shop' | 'Office' | 'Apartment' | 'Other';
export type UnitStatus = 'Available' | 'Rented' | 'Sold' | 'Reserved';

export const UNIT_TYPES: UnitType[] = ['Shop', 'Office', 'Apartment', 'Other'];
export const UNIT_STATUSES: UnitStatus[] = ['Available', 'Rented', 'Sold', 'Reserved'];

export interface SavePlaza {
  name: string;
  code: string | null;
  address: string | null;
  city: string | null;
  floors: number | null;
  notes: string | null;
}

export interface Plaza extends SavePlaza {
  id: string;
  createdAt: string;
  units: number;
  available: number;
  rented: number;
  sold: number;
  reserved: number;
  monthlyRent: number;
}

export interface SaveUnit {
  unitNo: string;
  floor: string | null;
  type: UnitType;
  status: UnitStatus;
  areaSqFt: number | null;
  monthlyRent: number | null;
  salePrice: number | null;
  occupantName: string | null;
  notes: string | null;
}

export interface Unit extends SaveUnit {
  id: string;
  plazaId: string;
  plazaName: string;
}

export interface PropertySummary {
  plazas: number;
  units: number;
  available: number;
  rented: number;
  sold: number;
  reserved: number;
  monthlyRent: number;
}

/** Status = text + icon + color (never color alone). */
export function unitStatusBadge(status: UnitStatus): BadgeCellValue {
  const variant = status === 'Available' ? 'success' : status === 'Rented' ? 'info' : status === 'Sold' ? 'neutral' : 'warning';
  return { text: status, variant };
}
