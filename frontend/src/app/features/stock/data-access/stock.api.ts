import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ProductType } from '../../products/data-access/products.api';

/** api: Core/Stock/StockEntities.cs. */
export type StoreKind = 'Raw' | 'Floor' | 'Finished' | 'Scrap' | 'General';
export type StockDocumentKind = 'Opening' | 'Transfer' | 'Adjustment';

export const STORE_KINDS: { value: StoreKind; label: string }[] = [
  { value: 'Raw', label: 'Raw material' },
  { value: 'Floor', label: 'Factory floor' },
  { value: 'Finished', label: 'Finished goods' },
  { value: 'Scrap', label: 'Scrap' },
  { value: 'General', label: 'General' },
];

export const storeKindLabel = (k: StoreKind): string => STORE_KINDS.find((x) => x.value === k)?.label ?? k;

/** The three stock documents, by URL slug (/app/stock/documents/new/:kind). */
export const STOCK_DOCUMENT_KINDS: { slug: string; kind: StockDocumentKind; label: string; hint: string }[] = [
  { slug: 'opening', kind: 'Opening', label: 'Opening stock', hint: 'Stock already on hand when you start, at its cost. Each line becomes a batch.' },
  { slug: 'transfer', kind: 'Transfer', label: 'Stock transfer', hint: 'Move stock to another store or branch. Batches keep their cost (oldest first).' },
  { slug: 'count', kind: 'Adjustment', label: 'Stock count', hint: 'Enter what you counted. The difference from the books is posted as a gain or a loss.' },
];

export const stockDocumentLabel = (k: StockDocumentKind): string => STOCK_DOCUMENT_KINDS.find((x) => x.kind === k)?.label ?? k;

/** Ledger document types (StockDocTypes). */
const DOC_TYPE_LABELS: Record<string, string> = {
  OPENING: 'Opening', GRN: 'Purchase', PURCHASE_RETURN: 'Purchase return', PROD_ISSUE: 'Issued to production', PROD_OUTPUT: 'Production output',
  SCRAP_RECOVERY: 'Scrap recovered', SALE: 'Sale', SALE_RETURN: 'Sale return', SCRAP_SALE: 'Scrap sale', TRANSFER_OUT: 'Transfer out',
  TRANSFER_IN: 'Transfer in', ADJUSTMENT: 'Stock count', GRN_CANCEL: 'Purchase cancelled', PURCH_RETURN_CANCEL: 'Purchase return cancelled', SALE_RET_CANCEL: 'Sale return cancelled',
  WEIGHT_FIX: 'Weight corrected',
};

export const docTypeLabel = (t: string): string => DOC_TYPE_LABELS[t] ?? t;

/** api: Modules/Stock/Stores/StoreModels.cs. InUse: has movements (close it, cannot delete). */
export interface Store {
  id: string;
  branchId: string;
  branchName: string;
  name: string;
  kind: StoreKind;
  sortOrder: number;
  isActive: boolean;
  inUse: boolean;
  /** Who may work it; empty = everyone in the branch (stock managers always may). */
  userIds: string[];
}

export interface StoreUserOption {
  id: string;
  name: string;
}

export interface SaveStore {
  branchId: string | null;
  name: string;
  kind: StoreKind;
  sortOrder: number | null;
  isActive: boolean;
  userIds?: string[];
}

/** api: Modules/Stock/Reports/StockReportModels.cs. */
export interface StockBalanceRow {
  productId: string;
  sku: string;
  name: string;
  type: ProductType;
  categoryPath: string | null;
  baseUnitCode: string;
  storeId: string | null;
  storeName: string | null;
  branchName: string | null;
  qty: number;
  value: number;
  avgCost: number | null;
  batches: number;
  reorderLevel: number | null;
  low: boolean;
  /** Products with colours or sizes: the row split by variant. */
  variants: StockVariantRow[];
}

/** One variant's stock. Name null = the default variant (stock from before the product had variants). */
export interface StockVariantRow {
  variantId: string;
  sku: string;
  name: string | null;
  isDefault: boolean;
  isActive: boolean;
  qty: number;
  value: number;
}

export interface StockBalanceReport {
  rows: StockBalanceRow[];
  totalValue: number;
}

export interface StockBatchRow {
  batchId: string;
  batchNo: string;
  receivedDate: string;
  sourceType: string;
  sourceDocNo: string | null;
  unitCost: number;
  lastPurchasePrice: number | null;
  qtyReceived: number;
  storeId: string;
  storeName: string;
  branchName: string;
  qty: number;
  value: number;
  expiry: string | null;
  variantId: string;
  /** "Red · 1/2""; null for a product without colours or sizes. */
  variantName: string | null;
}

export interface StockMovementRow {
  seq: number;
  date: string;
  docType: string;
  docId: string;
  docNo: string | null;
  storeName: string;
  batchNo: string;
  qtyIn: number;
  qtyOut: number;
  unitCost: number;
  valueIn: number;
  valueOut: number;
  balanceQty: number;
  balanceValue: number;
}

export interface StockMovementReport {
  productId: string;
  sku: string;
  name: string;
  baseUnitCode: string;
  openingQty: number;
  openingValue: number;
  rows: StockMovementRow[];
  closingQty: number;
  closingValue: number;
}

export interface BatchBalance {
  batchId: string;
  batchNo: string;
  receivedDate: string;
  unitCost: number;
  qty: number;
  value: number;
}

export interface StockPart {
  batchId: string;
  batchNo: string;
  receivedDate: string;
  qty: number;
  unitCost: number;
  value: number;
}

/** A product's batches in a store and what a quantity (base units) would take, oldest first. */
export interface StockPickPreview {
  batches: BatchBalance[];
  available: number;
  parts: StockPart[];
  value: number;
  shortage: string | null;
}

/** api: Modules/Stock/Documents/StockDocumentModels.cs. */
export interface StockLineInput {
  productId: string;
  /** The colour / size; null = none (a product without them). */
  variantId?: string | null;
  productUnitId: string;
  qty: number;
  rate?: number | null;
  batchId?: string | null;
  batchNo?: string | null;
  notes?: string | null;
  /** Opening stock: the new batch's expiry (yyyy-mm-dd). */
  expiry?: string | null;
  mfgDate?: string | null;
}

export interface StockDocumentListItem {
  id: string;
  kind: StockDocumentKind;
  docNo: string;
  date: string;
  branchId: string;
  storeName: string;
  toStoreName: string | null;
  toBranchName: string | null;
  lines: number;
  value: number;
  voucherNo: string | null;
  notes: string | null;
}

export interface StockLinePart {
  direction: 'In' | 'Out';
  batchId: string;
  batchNo: string;
  storeName: string;
  qty: number;
  unitCost: number;
  value: number;
}

export interface StockDocumentLine {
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
  bookQty: number | null;
  difference: number | null;
  unitCost: number | null;
  batchNo: string | null;
  value: number;
  notes: string | null;
  parts: StockLinePart[];
}

export interface StockDocument {
  id: string;
  kind: StockDocumentKind;
  docNo: string;
  date: string;
  branchId: string;
  branchName: string;
  storeId: string;
  storeName: string;
  toStoreId: string | null;
  toStoreName: string | null;
  toBranchName: string | null;
  value: number;
  journalEntryId: string | null;
  voucherNo: string | null;
  notes: string | null;
  createdAt: string;
  lines: StockDocumentLine[];
}

export type ExpiryStatus = 'Expired' | 'Near' | 'Ok';

export interface BatchExpiryRow {
  batchId: string;
  batchNo: string;
  productId: string;
  sku: string;
  productName: string;
  variantName: string | null;
  storeId: string;
  storeName: string;
  mfgDate: string | null;
  expiry: string;
  /** Below 0 = expired that many days ago. */
  daysLeft: number;
  status: ExpiryStatus;
  qty: number;
  baseUnitCode: string;
  value: number;
}

/** GET /api/stock/dashboard — what the stores hold now, what is low, and what moved in the period (api: StockDashboardService). */
export interface StockDashboard {
  from: string;
  to: string;
  storeId: string | null;
  totalValue: number;
  valueIn: number;
  valueOut: number;
  lowCount: number;
  outCount: number;
  stores: { storeId: string; name: string; branchId: string; branchName: string; kind: StoreKind; value: number; products: number }[];
  types: { type: ProductType; value: number }[];
  /** At or under the reorder level; qty ≤ 0 = out of stock. Base unit. */
  low: { productId: string; sku: string; name: string; unit: string; qty: number; reorderLevel: number }[];
  flows: { docType: string; valueIn: number; valueOut: number; documents: number }[];
  months: { month: string; in: number; out: number }[];
  recent: { id: string; docNo: string; kind: StockDocumentKind; date: string; storeName: string; toStoreName: string | null; value: number }[];
}

/** Stock ledger document types (api: StockDocTypes), as the dashboard names them. */
export const STOCK_DOC_TYPE_LABELS: Record<string, string> = {
  OPENING: 'Opening stock', GRN: 'Purchases received', GRN_CANCEL: 'Purchases cancelled', PURCHASE_RETURN: 'Purchase returns',
  PROD_ISSUE: 'Issued to production', PROD_OUTPUT: 'Made in production', SCRAP_RECOVERY: 'Scrap recovered', SALE: 'Sold',
  SALE_RETURN: 'Sale returns', SCRAP_SALE: 'Scrap sold', TRANSFER_OUT: 'Transferred out', TRANSFER_IN: 'Transferred in', ADJUSTMENT: 'Stock count',
  PURCH_RETURN_CANCEL: 'Purchase returns cancelled', SALE_RET_CANCEL: 'Sale returns cancelled', WEIGHT_FIX: 'Weights corrected',
};

@Injectable({ providedIn: 'root' })
export class StockApi {
  private readonly http = inject(HttpClient);

  dashboard(period: { from: string; to: string }, storeId: string | null): Observable<StockDashboard> {
    return this.http.get<StockDashboard>('/api/stock/dashboard', { params: { from: period.from, to: period.to, ...(storeId ? { storeId } : {}) } });
  }

  /** Open stock of dated batches, nearest expiry first (api: StockReportService.ExpiryAsync). */
  expiry(storeId?: string): Observable<BatchExpiryRow[]> {
    return this.http.get<BatchExpiryRow[]>('/api/stock/expiry', { params: storeId ? { storeId } : {} });
  }

  stores(): Observable<Store[]> {
    return this.http.get<Store[]>('/api/stock/stores');
  }

  /** Members who can be made a store's users (Stock.Manage). */
  storeUsers(): Observable<StoreUserOption[]> {
    return this.http.get<StoreUserOption[]>('/api/stock/stores/users');
  }

  createStore(body: SaveStore): Observable<Store> {
    return this.http.post<Store>('/api/stock/stores', body);
  }

  updateStore(id: string, body: SaveStore): Observable<Store> {
    return this.http.put<Store>(`/api/stock/stores/${id}`, body);
  }

  deleteStore(id: string): Observable<void> {
    return this.http.delete<void>(`/api/stock/stores/${id}`);
  }

  balances(filter: { storeId?: string | null; type?: ProductType | null; search?: string | null; byStore?: boolean; includeZero?: boolean }): Observable<StockBalanceReport> {
    let params = new HttpParams().set('byStore', !!filter.byStore).set('includeZero', !!filter.includeZero);
    if (filter.storeId) params = params.set('storeId', filter.storeId);
    if (filter.type) params = params.set('type', filter.type);
    if (filter.search) params = params.set('search', filter.search);
    return this.http.get<StockBalanceReport>('/api/stock/balances', { params });
  }

  /** Stock of each variant of a product (the colour × size picker); a store narrows it. */
  variants(productId: string, storeId: string | null): Observable<StockVariantRow[]> {
    const params = storeId ? new HttpParams().set('storeId', storeId) : new HttpParams();
    return this.http.get<StockVariantRow[]>(`/api/stock/products/${productId}/variants`, { params });
  }

  batches(productId: string, storeId: string | null, includeEmpty: boolean): Observable<StockBatchRow[]> {
    let params = new HttpParams().set('includeEmpty', includeEmpty);
    if (storeId) params = params.set('storeId', storeId);
    return this.http.get<StockBatchRow[]>(`/api/stock/products/${productId}/batches`, { params });
  }

  movements(productId: string, storeId: string | null, from: string | null, to: string | null): Observable<StockMovementReport> {
    let params = new HttpParams();
    if (storeId) params = params.set('storeId', storeId);
    if (from) params = params.set('from', from);
    if (to) params = params.set('to', to);
    return this.http.get<StockMovementReport>(`/api/stock/products/${productId}/movements`, { params });
  }

  /** qty in base units. */
  pick(storeId: string, productId: string, variantId: string | null, qty: number | null, batchId: string | null): Observable<StockPickPreview> {
    let params = new HttpParams().set('storeId', storeId).set('productId', productId);
    if (variantId) params = params.set('variantId', variantId);
    if (qty) params = params.set('qty', qty);
    if (batchId) params = params.set('batchId', batchId);
    return this.http.get<StockPickPreview>('/api/stock/pick', { params });
  }

  countSheet(storeId: string): Observable<StockBalanceRow[]> {
    return this.http.get<StockBalanceRow[]>(`/api/stock/stores/${storeId}/count-sheet`);
  }

  documents(kind: StockDocumentKind | null): Observable<StockDocumentListItem[]> {
    const params = kind ? new HttpParams().set('kind', kind) : undefined;
    return this.http.get<StockDocumentListItem[]>('/api/stock/documents', { params });
  }

  document(id: string): Observable<StockDocument> {
    return this.http.get<StockDocument>(`/api/stock/documents/${id}`);
  }

  postOpening(body: { storeId: string; date: string; notes: string | null; lines: StockLineInput[] }): Observable<StockDocument> {
    return this.http.post<StockDocument>('/api/stock/documents/opening', body);
  }

  postTransfer(body: { fromStoreId: string; toStoreId: string; date: string; notes: string | null; lines: StockLineInput[] }): Observable<StockDocument> {
    return this.http.post<StockDocument>('/api/stock/documents/transfer', body);
  }

  postCount(body: { storeId: string; date: string; notes: string | null; lines: StockLineInput[] }): Observable<StockDocument> {
    return this.http.post<StockDocument>('/api/stock/documents/count', body);
  }
}
