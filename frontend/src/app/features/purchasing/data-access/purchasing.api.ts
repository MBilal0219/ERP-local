import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ProductType } from '../../products/data-access/products.api';

/** api: Core/Purchasing/PurchaseEntities.cs. */
export type PurchaseStatus = 'Draft' | 'Posted' | 'Cancelled';
export type LandedCostBasis = 'Value' | 'Quantity';

export const PURCHASE_STATUSES: { value: PurchaseStatus; label: string; variant: 'neutral' | 'success' | 'warning' }[] = [
  { value: 'Draft', label: 'Draft', variant: 'neutral' },
  { value: 'Posted', label: 'Posted', variant: 'success' },
  { value: 'Cancelled', label: 'Cancelled', variant: 'warning' },
];

export const purchaseStatus = (s: PurchaseStatus) => PURCHASE_STATUSES.find((x) => x.value === s) ?? PURCHASE_STATUSES[0];

/** api: Modules/Purchasing/PurchaseModels.cs. */
export interface PurchaseLineInput {
  productId: string;
  /** The colour / size; null = none (a product without them). */
  variantId?: string | null;
  productUnitId: string;
  qty: number;
  rate: number;
  discountPercent?: number | null;
  discountAmount?: number | null;
  batchNo?: string | null;
  expiry?: string | null;
  mfgDate?: string | null;
  weightSlipNo?: string | null;
  notes?: string | null;
}

export interface SavePurchase {
  vendorPartyId: string;
  storeId: string;
  date: string;
  vendorBillNo: string | null;
  dueDate: string | null;
  biltyNo: string | null;
  vehicleNo: string | null;
  notes: string | null;
  discount: number;
  freight: number;
  otherCharges: number;
  landedBasis: LandedCostBasis;
  paidAmount: number;
  paidFromAccountId: string | null;
  lines: PurchaseLineInput[];
}

export interface PurchaseListItem {
  id: string;
  status: PurchaseStatus;
  purchaseNo: string | null;
  date: string;
  vendorPartyId: string;
  vendorName: string;
  vendorBillNo: string | null;
  branchId: string;
  storeName: string;
  lineCount: number;
  total: number;
  paidAmount: number;
  /** Posted: still owed on it after the vendor's payments (oldest bill first). */
  outstanding: number | null;
  dueDate: string | null;
  voucherNo: string | null;
}

export interface PurchaseLine {
  id: string;
  lineNo: number;
  productId: string;
  /** The colour / size (the default variant for a product without them). */
  variantId: string;
  variantSku: string;
  /** "Red · 1/2""; null for the default variant. */
  variantName: string | null;
  sku: string;
  productName: string;
  productType: ProductType;
  productUnitId: string;
  unitCode: string;
  qty: number;
  factor: number;
  baseQty: number;
  baseUnitCode: string;
  rate: number;
  discountPercent: number;
  discountAmount: number;
  amount: number;
  landedShare: number;
  unitCost: number | null;
  batchNo: string | null;
  expiry: string | null;
  mfgDate: string | null;
  batchId: string | null;
  weightSlipNo: string | null;
  notes: string | null;
  /** Sales tax copied on the line when it was saved. */
  taxPercent: number;
  taxAmount: number;
}

export interface Purchase {
  id: string;
  status: PurchaseStatus;
  purchaseNo: string | null;
  date: string;
  vendorPartyId: string;
  vendorName: string;
  vendorAccountId: string;
  vendorBillNo: string | null;
  dueDate: string | null;
  biltyNo: string | null;
  vehicleNo: string | null;
  notes: string | null;
  branchId: string;
  branchName: string;
  storeId: string;
  storeName: string;
  subtotal: number;
  discount: number;
  freight: number;
  otherCharges: number;
  landedBasis: LandedCostBasis;
  total: number;
  paidAmount: number;
  paidFromAccountId: string | null;
  paidFromName: string | null;
  outstanding: number | null;
  journalEntryId: string | null;
  voucherNo: string | null;
  paymentEntryId: string | null;
  paymentVoucherNo: string | null;
  postedAt: string | null;
  cancelDate: string | null;
  cancelReason: string | null;
  /** Posted and none of its stock used yet. */
  canCancel: boolean;
  createdAt: string;
  lines: PurchaseLine[];
  taxTotal: number;
}

export interface PayableBill {
  entryId: string;
  voucherNo: string;
  date: string;
  dueDate: string;
  purchaseId: string | null;
  reference: string | null;
  amount: number;
  outstanding: number;
  daysOverdue: number;
}

/** Balance < 0 = an advance paid to the vendor. */
export interface PayablesRow {
  partyId: string;
  code: string;
  name: string;
  accountId: string;
  creditDays: number | null;
  balance: number;
  notDue: number;
  days1To30: number;
  days31To60: number;
  days61To90: number;
  over90: number;
  oldestDue: string | null;
}

export interface PayablesReport {
  asOf: string;
  rows: PayablesRow[];
  total: number;
  advances: number;
}

/** GET /api/purchasing/dashboard (api: PurchasingDashboardService). Payables: as on the Payables page on the period's last day. */
export interface PurchasingDashboard {
  from: string;
  to: string;
  total: number;
  count: number;
  previousFrom: string;
  previousTo: string;
  previousTotal: number;
  drafts: number;
  draftsValue: number;
  payable: number;
  overdue: number;
  advances: number;
  months: { month: string; total: number; count: number }[];
  topVendors: { partyId: string; name: string; total: number; count: number }[];
  branches: { branchId: string; name: string; total: number; count: number }[];
  overdueVendors: { partyId: string; name: string; accountId: string; overdue: number; oldestDue: string | null }[];
}

const BASE = '/api/purchasing';

@Injectable({ providedIn: 'root' })
export class PurchasingApi {
  private readonly http = inject(HttpClient);

  purchases(filter: { status?: PurchaseStatus | null; vendorId?: string | null; from?: string | null; to?: string | null } = {}): Observable<PurchaseListItem[]> {
    let params = new HttpParams();
    for (const [k, v] of Object.entries(filter)) if (v) params = params.set(k, v);
    return this.http.get<PurchaseListItem[]>(`${BASE}/purchases`, { params });
  }

  purchase(id: string): Observable<Purchase> {
    return this.http.get<Purchase>(`${BASE}/purchases/${id}`);
  }

  /** The bill's sales tax and total as saving would work them out; writes nothing. */
  preview(body: SavePurchase): Observable<{ taxTotal: number; total: number }> {
    return this.http.post<{ taxTotal: number; total: number }>(`${BASE}/purchases/preview`, body);
  }

  /** A new draft; `post` also posts it. */
  create(body: SavePurchase, post: boolean): Observable<Purchase> {
    return this.http.post<Purchase>(`${BASE}/purchases`, body, { params: post ? { post: true } : {} });
  }

  update(id: string, body: SavePurchase): Observable<Purchase> {
    return this.http.put<Purchase>(`${BASE}/purchases/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/purchases/${id}`);
  }

  post(id: string): Observable<Purchase> {
    return this.http.post<Purchase>(`${BASE}/purchases/${id}/post`, {});
  }

  cancel(id: string, date: string, reason: string): Observable<Purchase> {
    return this.http.post<Purchase>(`${BASE}/purchases/${id}/cancel`, { date, reason });
  }

  dashboard(period: { from: string; to: string }): Observable<PurchasingDashboard> {
    return this.http.get<PurchasingDashboard>(`${BASE}/dashboard`, { params: { from: period.from, to: period.to } });
  }

  payables(asOf: string | null, search: string | null): Observable<PayablesReport> {
    let params = new HttpParams();
    if (asOf) params = params.set('asOf', asOf);
    if (search) params = params.set('search', search);
    return this.http.get<PayablesReport>(`${BASE}/payables`, { params });
  }

  bills(accountId: string, asOf: string | null): Observable<PayableBill[]> {
    return this.http.get<PayableBill[]>(`${BASE}/payables/${accountId}/bills`, { params: asOf ? { asOf } : {} });
  }
}
