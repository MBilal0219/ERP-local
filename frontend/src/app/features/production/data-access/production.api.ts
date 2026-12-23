import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { StatusVariant } from '../../../shared/components/status-badge/status-badge';

/** api: Core/Production/ProductionEntities.cs. */
export type ProductionStatus = 'Planned' | 'InProgress' | 'Completed' | 'Cancelled';

export const PRODUCTION_STATUSES: { value: ProductionStatus; label: string; variant: StatusVariant }[] = [
  { value: 'Planned', label: 'Planned', variant: 'neutral' },
  { value: 'InProgress', label: 'In progress', variant: 'info' },
  { value: 'Completed', label: 'Completed', variant: 'success' },
  { value: 'Cancelled', label: 'Cancelled', variant: 'warning' },
];

export const productionStatus = (s: ProductionStatus) => PRODUCTION_STATUSES.find((x) => x.value === s) ?? PRODUCTION_STATUSES[0];

/** api: Modules/Production/ProductionModels.cs. Quantities are in base units. */
export interface MakeableProduct {
  id: string;
  sku: string;
  name: string;
  baseUnitCode: string;
  bomId: string;
  bomVersion: number;
  outputQty: number;
  costPerUnit: number;
}

export interface PlanMaterial {
  productId: string;
  sku: string;
  name: string;
  unitCode: string;
  required: number;
  available: number;
  issued: number;
  issuedValue: number;
  standardCost: number;
}

export interface PlanScrap {
  productId: string;
  name: string;
  unitCode: string;
  qty: number;
  rate: number;
}

export interface ProductionPlan {
  productId: string;
  productName: string;
  baseUnitCode: string;
  bomId: string;
  bomVersion: number;
  plannedQty: number;
  materials: PlanMaterial[];
  scrap: PlanScrap[];
  labourPerPiece: number;
  standardUnitCost: number;
  missing: string[];
}

export interface SaveProductionOrder {
  productId: string;
  plannedQty: number;
  date: string;
  rawStoreId: string;
  finishedStoreId: string;
  contractorPartyId: string | null;
  notes: string | null;
}

export interface ProductionListItem {
  id: string;
  orderNo: string;
  date: string;
  status: ProductionStatus;
  productId: string;
  productName: string;
  baseUnitCode: string;
  plannedQty: number;
  goodQty: number;
  unitCost: number;
  standardUnitCost: number;
  rawStoreName: string;
  finishedStoreName: string;
  branchId: string;
}

export interface ProductionIssueItem {
  id: string;
  date: string;
  value: number;
  voucherNo: string | null;
}

export interface ProductionScrapItem {
  productId: string;
  name: string;
  unitCode: string;
  qty: number;
  rate: number;
  value: number;
}

export interface ProductionOrder {
  id: string;
  orderNo: string;
  date: string;
  status: ProductionStatus;
  branchId: string;
  productId: string;
  productName: string;
  baseUnitCode: string;
  bomId: string;
  bomVersion: number;
  plannedQty: number;
  rawStoreId: string;
  rawStoreName: string;
  finishedStoreId: string;
  finishedStoreName: string;
  contractorPartyId: string | null;
  contractorName: string | null;
  notes: string | null;
  standardUnitCost: number;
  labourPerPiece: number;
  materials: PlanMaterial[];
  plannedScrap: PlanScrap[];
  issues: ProductionIssueItem[];
  completedDate: string | null;
  goodQty: number;
  rejectedQty: number;
  materialCost: number;
  labourCost: number;
  scrapValue: number;
  totalCost: number;
  unitCost: number;
  finishVoucherNo: string | null;
  scrap: ProductionScrapItem[];
  cancelDate: string | null;
  cancelReason: string | null;
  createdAt: string;
  /** The colour / size made; null when the product has none. */
  outputVariantName: string | null;
}

export interface FinishProduction {
  date: string;
  goodQty: number;
  rejectedQty: number;
  labourCost: number;
  scrap: { productId: string; qty: number }[];
  /** The colour / size made, for a product that has them. */
  variantId: string | null;
}

@Injectable({ providedIn: 'root' })
export class ProductionApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/production';

  makeable(): Observable<MakeableProduct[]> {
    return this.http.get<MakeableProduct[]>(`${this.base}/makeable`);
  }

  plan(productId: string, qty: number, rawStoreId: string | null): Observable<ProductionPlan> {
    let params = new HttpParams().set('productId', productId).set('qty', qty);
    if (rawStoreId) params = params.set('rawStoreId', rawStoreId);
    return this.http.get<ProductionPlan>(`${this.base}/plan`, { params });
  }

  orders(status: ProductionStatus | null): Observable<ProductionListItem[]> {
    const params = status ? new HttpParams().set('status', status) : undefined;
    return this.http.get<ProductionListItem[]>(`${this.base}/orders`, { params });
  }

  order(id: string): Observable<ProductionOrder> {
    return this.http.get<ProductionOrder>(`${this.base}/orders/${id}`);
  }

  create(body: SaveProductionOrder): Observable<ProductionOrder> {
    return this.http.post<ProductionOrder>(`${this.base}/orders`, body);
  }

  update(id: string, body: SaveProductionOrder): Observable<ProductionOrder> {
    return this.http.put<ProductionOrder>(`${this.base}/orders/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/orders/${id}`);
  }

  issue(id: string, date: string, lines: { productId: string; qty: number }[]): Observable<ProductionOrder> {
    return this.http.post<ProductionOrder>(`${this.base}/orders/${id}/issue`, { date, lines });
  }

  finish(id: string, body: FinishProduction): Observable<ProductionOrder> {
    return this.http.post<ProductionOrder>(`${this.base}/orders/${id}/finish`, body);
  }

  cancel(id: string, date: string, reason: string): Observable<ProductionOrder> {
    return this.http.post<ProductionOrder>(`${this.base}/orders/${id}/cancel`, { date, reason });
  }
}
