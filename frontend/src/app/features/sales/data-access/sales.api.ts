import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ProductType } from '../../products/data-access/products.api';

/** api: Core/Sales/SaleEntities.cs. */
export type SaleStatus = 'Draft' | 'Posted' | 'Cancelled';
export type PriceList = 'Retail' | 'Wholesale' | 'Dealer';
export type SaleRuleMode = 'Warn' | 'Block';
/** An invoice (its lines may also take goods back), or a sales return of goods only. */
export type SaleKind = 'Invoice' | 'Return';

/** Where each kind lives and what it is called. */
export const SALE_KINDS: Record<SaleKind, { base: string; title: string; noun: string; series: string; newTitle: string; empty: string }> = {
  Invoice: { base: '/app/sales/invoices', title: 'Sales invoices', noun: 'invoice', series: 'SIN', newTitle: 'New sale', empty: 'No sales yet' },
  Return: { base: '/app/sales/returns', title: 'Sales returns', noun: 'return', series: 'SRT', newTitle: 'New sales return', empty: 'No returns yet' },
};

export const SALE_STATUSES: { value: SaleStatus; label: string; variant: 'neutral' | 'success' | 'warning' }[] = [
  { value: 'Draft', label: 'Draft', variant: 'neutral' },
  { value: 'Posted', label: 'Posted', variant: 'success' },
  { value: 'Cancelled', label: 'Cancelled', variant: 'warning' },
];

export const saleStatus = (s: SaleStatus) => SALE_STATUSES.find((x) => x.value === s) ?? SALE_STATUSES[0];

export const PRICE_LISTS: { value: PriceList; label: string }[] = [
  { value: 'Retail', label: 'Retail' },
  { value: 'Wholesale', label: 'Wholesale' },
  { value: 'Dealer', label: 'Dealer' },
];

/** api: Modules/Sales/SaleModels.cs. */
export interface SaleLineInput {
  productId: string;
  /** The colour / size; null = none (a product without them). */
  variantId?: string | null;
  productUnitId: string;
  qty: number;
  rate: number;
  discountPercent?: number | null;
  discountAmount?: number | null;
  /** Take only this batch; null = FIFO. */
  batchId?: string | null;
  notes?: string | null;
  /** The goods come back (an R line). */
  isReturn?: boolean;
  /** Return line: the posted invoice line they were sold on; its product, unit, rate, discount and tax are used. */
  returnOfLineId?: string | null;
}

/** customerPartyId null = walk-in cash customer: receivedAmount must be the whole total. */
export interface SaveSale {
  customerPartyId: string | null;
  walkInName: string | null;
  walkInPhone: string | null;
  storeId: string;
  date: string;
  priceList: PriceList;
  dueDate: string | null;
  customerRef: string | null;
  biltyNo: string | null;
  vehicleNo: string | null;
  notes: string | null;
  discount: number;
  freight: number;
  receivedAmount: number;
  receivedAccountId: string | null;
  lines: SaleLineInput[];
  kind?: SaleKind;
}

export interface SaleListItem {
  id: string;
  status: SaleStatus;
  invoiceNo: string | null;
  date: string;
  customerPartyId: string | null;
  customerName: string;
  branchId: string;
  storeName: string;
  lineCount: number;
  total: number;
  receivedAmount: number;
  /** Posted: still to be received on it (oldest invoice paid first). */
  outstanding: number | null;
  /** Posted: subtotal − discount − cost. */
  profit: number | null;
  dueDate: string | null;
  voucherNo: string | null;
  kind: SaleKind;
  /** What came back on its return lines (amount + tax). */
  returnTotal: number;
}

export interface SaleLineBatch {
  batchId: string;
  batchNo: string;
  baseQty: number;
  unitCost: number;
  value: number;
}

export interface SaleLine {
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
  productNameUr: string | null;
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
  batchId: string | null;
  batchNo: string | null;
  costAmount: number | null;
  profit: number | null;
  notes: string | null;
  batches: SaleLineBatch[];
  /** Sales tax copied on the line when it was saved: the rate of the invoice date (or the product's own). */
  taxPercent: number;
  taxAmount: number;
  isReturn: boolean;
  returnOfLineId: string | null;
  /** The invoice the goods came back from. */
  returnOfNo: string | null;
}

/** A document that took goods of this invoice back. */
export interface SaleReturnLink {
  id: string;
  kind: SaleKind;
  status: SaleStatus;
  no: string | null;
  date: string;
}

/** A posted invoice line goods can still come back on; quantities in the base unit. */
export interface ReturnableSaleLine {
  lineId: string;
  saleId: string;
  invoiceNo: string;
  date: string;
  productId: string;
  sku: string;
  productName: string;
  variantId: string;
  variantName: string | null;
  productUnitId: string;
  unitCode: string;
  factor: number;
  qty: number;
  baseQty: number;
  returned: number;
  rate: number;
  taxPercent: number;
  baseUnitCode: string;
}

export interface Sale {
  id: string;
  status: SaleStatus;
  invoiceNo: string | null;
  date: string;
  customerPartyId: string | null;
  customerName: string;
  customerNameUr: string | null;
  customerAccountId: string | null;
  customerPhone: string | null;
  customerAddress: string | null;
  walkInName: string | null;
  walkInPhone: string | null;
  priceList: PriceList;
  dueDate: string | null;
  customerRef: string | null;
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
  total: number;
  receivedAmount: number;
  receivedAccountId: string | null;
  receivedAccountName: string | null;
  costTotal: number | null;
  profit: number | null;
  outstanding: number | null;
  /** The customer's balance before this invoice (posted: just before it; draft: now). */
  customerBalance: number | null;
  creditLimit: number | null;
  journalEntryId: string | null;
  voucherNo: string | null;
  receiptEntryId: string | null;
  receiptVoucherNo: string | null;
  postedAt: string | null;
  cancelDate: string | null;
  cancelReason: string | null;
  createdAt: string;
  lines: SaleLine[];
  taxTotal: number;
  customerNtn: string | null;
  customerStrn: string | null;
  kind: SaleKind;
  /** Documents that took goods of this one back. */
  returns: SaleReturnLink[];
  /** Posted, and nothing of it is back on a live document. */
  canCancel: boolean;
}

export interface SalePreviewLine {
  lineNo: number;
  baseQty: number;
  cost: number | null;
  profit: number | null;
  short: boolean;
  available: number;
  belowCost: boolean;
}

/** What posting would do, without writing. `blocked`: posting would be refused (a stop rule, or not enough stock). */
export interface SalePreview {
  subtotal: number;
  total: number;
  cost: number | null;
  profit: number | null;
  customerBalance: number | null;
  newBalance: number | null;
  creditLimit: number | null;
  lines: SalePreviewLine[];
  warnings: string[];
  blocked: boolean;
  taxTotal: number;
}

/** Balance < 0 = an advance received from the customer. */
export interface ReceivablesRow {
  partyId: string;
  code: string;
  name: string;
  accountId: string;
  creditDays: number | null;
  creditLimit: number | null;
  balance: number;
  notDue: number;
  days1To30: number;
  days31To60: number;
  days61To90: number;
  over90: number;
  oldestDue: string | null;
}

export interface ReceivablesReport {
  asOf: string;
  rows: ReceivablesRow[];
  total: number;
  advances: number;
}

export interface SalesSettings {
  creditLimit: SaleRuleMode;
  belowCost: SaleRuleMode;
  defaultPriceList: PriceList;
  /** False: an invoice line of an item in the customer's price policy must sell at the policy rate. */
  policyAllowManualRate: boolean;
  /** Goods may come back without their invoice, into the product's latest batch at its cost. */
  returnWithoutInvoice: boolean;
}

export interface PricePolicyVersion {
  id: string;
  partyId: string;
  versionNo: number;
  effectiveDate: string;
  remarks: string | null;
  itemCount: number;
}

export interface PricePolicyRate {
  productId: string;
  sku: string;
  name: string;
  baseUnitCode: string;
  /** Per base unit. */
  rate: number;
}

export interface PricePolicyDetail {
  id: string;
  partyId: string;
  versionNo: number;
  effectiveDate: string;
  remarks: string | null;
  rates: PricePolicyRate[];
}

export interface SavePricePolicy {
  partyId: string;
  effectiveDate: string;
  remarks: string | null;
  rates: { productId: string; rate: number }[];
}

/** The version in force for a customer on a date; versionNo null = no policy yet. Rates per base unit by product id. */
export interface PricePolicyLookup {
  versionNo: number | null;
  effectiveDate: string | null;
  allowManualRate: boolean;
  rates: Record<string, number>;
}

const BASE = '/api/sales';

/** GET /api/sales/dashboard (api: SalesDashboardService). Total: posted bills net of returns, with tax and freight. */
export interface SalesDashboard {
  from: string;
  to: string;
  total: number;
  /** Invoices posted in the period. */
  count: number;
  /** What the period's returns credited. */
  returns: number;
  returnCount: number;
  previousFrom: string;
  previousTo: string;
  previousTotal: number;
  /** Held / unposted invoices, any date. */
  drafts: number;
}

@Injectable({ providedIn: 'root' })
export class SalesApi {
  private readonly http = inject(HttpClient);

  /** `ids`: only these sales (a live change), still within the other filters. */
  invoices(filter: { status?: SaleStatus | null; customerId?: string | null; from?: string | null; to?: string | null; kind?: SaleKind | null; ids?: readonly string[]; search?: string; page?: number; pageSize?: number } = {}): Observable<{ items: SaleListItem[]; total: number }> {
    const { ids, ...rest } = filter;
    let params = new HttpParams().appendAll({ ids: [...(ids ?? [])] });
    for (const [k, v] of Object.entries(rest)) if (v) params = params.set(k, v);
    return this.http.get<{ items: SaleListItem[]; total: number }>(`${BASE}/invoices`, { params });
  }

  invoice(id: string): Observable<Sale> {
    return this.http.get<Sale>(`${BASE}/invoices/${id}`);
  }

  /** `id`: the draft being edited, so its own return lines do not count against what is left. */
  preview(body: SaveSale, id: string | null = null): Observable<SalePreview> {
    return this.http.post<SalePreview>(`${BASE}/invoices/preview`, body, { params: id ? { id } : {} });
  }

  /** Posted invoice lines that can still come back: the customer's, or (null) walk-in invoices. */
  returnable(customerId: string | null, exceptId: string | null): Observable<ReturnableSaleLine[]> {
    let params = new HttpParams();
    if (customerId) params = params.set('customerId', customerId);
    if (exceptId) params = params.set('exceptId', exceptId);
    return this.http.get<ReturnableSaleLine[]>(`${BASE}/invoices/returnable`, { params });
  }

  /** A new draft; `post` also posts it. */
  create(body: SaveSale, post: boolean): Observable<Sale> {
    return this.http.post<Sale>(`${BASE}/invoices`, body, { params: post ? { post: true } : {} });
  }

  update(id: string, body: SaveSale): Observable<Sale> {
    return this.http.put<Sale>(`${BASE}/invoices/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/invoices/${id}`);
  }

  post(id: string): Observable<Sale> {
    return this.http.post<Sale>(`${BASE}/invoices/${id}/post`, {});
  }

  cancel(id: string, date: string, reason: string): Observable<Sale> {
    return this.http.post<Sale>(`${BASE}/invoices/${id}/cancel`, { date, reason });
  }

  receivables(asOf: string | null, search: string | null): Observable<ReceivablesReport> {
    let params = new HttpParams();
    if (asOf) params = params.set('asOf', asOf);
    if (search) params = params.set('search', search);
    return this.http.get<ReceivablesReport>(`${BASE}/receivables`, { params });
  }

  dashboard(period: { from: string; to: string }): Observable<SalesDashboard> {
    return this.http.get<SalesDashboard>(`${BASE}/dashboard`, { params: { from: period.from, to: period.to } });
  }

  settings(): Observable<SalesSettings> {
    return this.http.get<SalesSettings>(`${BASE}/settings`);
  }

  saveSettings(body: SalesSettings): Observable<SalesSettings> {
    return this.http.put<SalesSettings>(`${BASE}/settings`, body);
  }

  policyVersions(partyId: string): Observable<PricePolicyVersion[]> {
    return this.http.get<PricePolicyVersion[]>(`${BASE}/price-policy`, { params: { partyId } });
  }

  policy(id: string): Observable<PricePolicyDetail> {
    return this.http.get<PricePolicyDetail>(`${BASE}/price-policy/${id}`);
  }

  policyLookup(partyId: string, date: string): Observable<PricePolicyLookup> {
    return this.http.get<PricePolicyLookup>(`${BASE}/price-policy/lookup`, { params: { partyId, date } });
  }

  createPolicy(body: SavePricePolicy): Observable<PricePolicyDetail> {
    return this.http.post<PricePolicyDetail>(`${BASE}/price-policy`, body);
  }

  updatePolicy(id: string, body: SavePricePolicy): Observable<PricePolicyDetail> {
    return this.http.put<PricePolicyDetail>(`${BASE}/price-policy/${id}`, body);
  }

  deletePolicy(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/price-policy/${id}`);
  }
}
