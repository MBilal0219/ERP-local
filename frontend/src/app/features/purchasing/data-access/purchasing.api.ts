import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ProductType } from '../../products/data-access/products.api';

/** api: Core/Purchasing/PurchaseEntities.cs. */
export type PurchaseStatus = 'Draft' | 'Posted' | 'Cancelled';
export type LandedCostBasis = 'Value' | 'Quantity';
/** Direct: goods and bill on one screen. Grn: goods only. Bill: the vendor's bill of posted GRN lines. Return: goods sent back to the vendor. */
export type PurchaseKind = 'Direct' | 'Grn' | 'Bill' | 'Return';

/** Where each kind lives and what it is called. Every kind opens on the same detail and form pages. */
export const PURCHASE_KINDS: Record<PurchaseKind, { base: string; title: string; noun: string; series: string }> = {
  Direct: { base: '/app/purchasing/purchases', title: 'Purchases', noun: 'purchase', series: 'PUR' },
  Grn: { base: '/app/purchasing/grns', title: 'Goods received (GRN)', noun: 'GRN', series: 'GRN' },
  Bill: { base: '/app/purchasing/bills', title: 'Purchase bills', noun: 'bill', series: 'PUR' },
  Return: { base: '/app/purchasing/returns', title: 'Purchase returns', noun: 'return', series: 'PRT' },
};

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
  /** GRN / direct: the purchase order line received against. */
  orderLineId?: string | null;
  /** Bill: the GRN line billed (its qty, unit and lot are used). */
  grnLineId?: string | null;
  /** Return: the posted purchase or bill line sent back (its unit, colour / size and batch are used). */
  returnOfLineId?: string | null;
}

export interface SavePurchase {
  kind: PurchaseKind;
  vendorPartyId: string;
  storeId: string;
  date: string;
  vendorBillNo: string | null;
  dueDate: string | null;
  biltyNo: string | null;
  vehicleNo: string | null;
  gatePassNo: string | null;
  driverName: string | null;
  transporter: string | null;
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
  kind: PurchaseKind;
  /** GRN: lines on a bill (draft or posted). */
  billedLines: number | null;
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
  orderLineId: string | null;
  orderNo: string | null;
  grnLineId: string | null;
  grnNo: string | null;
  /** Bill line: the rate on its GRN. */
  grnRate: number | null;
  /** Return line: the purchase or bill line it sends back. */
  returnOfLineId: string | null;
  returnOfNo: string | null;
  /** Posted purchase / GRN line weighed again after posting: its weight now, in the base unit; null = never. */
  weighedBaseQty?: number | null;
}

/** A posted purchase or bill line of the vendor with some left to send back (`returned` counts draft returns too). */
export interface ReturnableLine {
  purchaseId: string;
  purchaseNo: string;
  date: string;
  storeId: string;
  storeName: string;
  line: PurchaseLine;
  returned: number;
}

/** The vendor's latest posted rate of a product in one colour / size and unit. */
export interface LastPurchaseRate {
  variantId: string;
  productUnitId: string;
  rate: number;
  date: string;
  purchaseNo: string | null;
}

/** A posted GRN line no bill has taken yet. */
export interface UnbilledGrnLine {
  grnId: string;
  grnNo: string;
  date: string;
  storeId: string;
  storeName: string;
  line: PurchaseLine;
}

export type PurchaseOrderStatus = 'Open' | 'Closed';

export interface PurchaseOrderLineInput {
  productId: string;
  variantId?: string | null;
  productUnitId: string;
  qty: number;
  rate: number;
  notes?: string | null;
}

export interface SavePurchaseOrder {
  vendorPartyId: string;
  storeId: string;
  date: string;
  expectedDate: string | null;
  notes: string | null;
  lines: PurchaseOrderLineInput[];
}

export interface PurchaseOrderListItem {
  id: string;
  orderNo: string;
  status: PurchaseOrderStatus;
  date: string;
  expectedDate: string | null;
  vendorPartyId: string;
  vendorName: string;
  branchId: string;
  storeName: string;
  lineCount: number;
  total: number;
  /** Share of the value received, 0–1. */
  received: number;
}

export interface PurchaseOrderLine {
  id: string;
  lineNo: number;
  productId: string;
  sku: string;
  productName: string;
  variantId: string;
  variantSku: string;
  variantName: string | null;
  productUnitId: string;
  unitCode: string;
  qty: number;
  factor: number;
  baseQty: number;
  baseUnitCode: string;
  rate: number;
  amount: number;
  notes: string | null;
  receivedQty: number;
  remainingQty: number;
}

export interface PurchaseOrder {
  id: string;
  orderNo: string;
  status: PurchaseOrderStatus;
  date: string;
  expectedDate: string | null;
  vendorPartyId: string;
  vendorName: string;
  branchId: string;
  branchName: string;
  storeId: string;
  storeName: string;
  notes: string | null;
  total: number;
  received: number;
  /** No GRN names it yet: it can be edited or deleted. */
  canChange: boolean;
  createdAt: string;
  lines: PurchaseOrderLine[];
  receipts: { id: string; purchaseNo: string | null; kind: PurchaseKind; status: PurchaseStatus; date: string }[];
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
  gatePassNo: string | null;
  driverName: string | null;
  transporter: string | null;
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
  kind: PurchaseKind;
  /** GRN: the bills its lines are on. */
  bills: { id: string; purchaseNo: string | null; status: PurchaseStatus }[] | null;
  /** Purchase or bill: the returns that send its lines back. */
  returns: { id: string; purchaseNo: string | null; status: PurchaseStatus }[] | null;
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

  /** `ids`: only these purchases (a live change), still within the other filters. */
  purchases(filter: { status?: PurchaseStatus | null; vendorId?: string | null; from?: string | null; to?: string | null; kind?: PurchaseKind | null; ids?: readonly string[]; search?: string; page?: number; pageSize?: number } = {}): Observable<{ items: PurchaseListItem[]; total: number }> {
    const { ids, ...rest } = filter;
    let params = new HttpParams().appendAll({ ids: [...(ids ?? [])] });
    for (const [k, v] of Object.entries(rest)) if (v) params = params.set(k, v);
    return this.http.get<{ items: PurchaseListItem[]; total: number }>(`${BASE}/purchases`, { params });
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

  /** Back to a draft to correct it; posting again keeps its number. */
  unpost(id: string): Observable<Purchase> {
    return this.http.post<Purchase>(`${BASE}/purchases/${id}/unpost`, {});
  }

  /** Weight fix: the lot now holds qty (in the line's unit); the bill and the vendor stay, the lot's cost a unit follows. */
  reweigh(id: string, lineId: string, qty: number, reason: string | null): Observable<Purchase> {
    return this.http.post<Purchase>(`${BASE}/purchases/${id}/lines/${lineId}/reweigh`, { qty, reason });
  }

  /** Posted GRN lines of the vendor no bill has taken yet. */
  unbilled(vendorId: string): Observable<UnbilledGrnLine[]> {
    return this.http.get<UnbilledGrnLine[]>(`${BASE}/grns/unbilled`, { params: { vendorId } });
  }

  /** Posted purchase and bill lines of the vendor with some left to send back; `exceptId`: the draft return being edited. */
  returnable(vendorId: string, exceptId?: string | null): Observable<ReturnableLine[]> {
    return this.http.get<ReturnableLine[]>(`${BASE}/purchases/returnable`, { params: exceptId ? { vendorId, exceptId } : { vendorId } });
  }

  /** The vendor's latest posted rates of a product, per colour / size and unit. */
  lastRates(vendorId: string, productId: string): Observable<LastPurchaseRate[]> {
    return this.http.get<LastPurchaseRate[]>(`${BASE}/purchases/last-rates`, { params: { vendorId, productId } });
  }

  orders(filter: { status?: PurchaseOrderStatus | null; vendorId?: string | null } = {}): Observable<PurchaseOrderListItem[]> {
    let params = new HttpParams();
    for (const [k, v] of Object.entries(filter)) if (v) params = params.set(k, v);
    return this.http.get<PurchaseOrderListItem[]>(`${BASE}/orders`, { params });
  }

  order(id: string): Observable<PurchaseOrder> {
    return this.http.get<PurchaseOrder>(`${BASE}/orders/${id}`);
  }

  createOrder(body: SavePurchaseOrder): Observable<PurchaseOrder> {
    return this.http.post<PurchaseOrder>(`${BASE}/orders`, body);
  }

  updateOrder(id: string, body: SavePurchaseOrder): Observable<PurchaseOrder> {
    return this.http.put<PurchaseOrder>(`${BASE}/orders/${id}`, body);
  }

  removeOrder(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/orders/${id}`);
  }

  setOrderClosed(id: string, closed: boolean): Observable<PurchaseOrder> {
    return this.http.post<PurchaseOrder>(`${BASE}/orders/${id}/${closed ? 'close' : 'reopen'}`, {});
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
