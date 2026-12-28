import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideChevronDown, lucideChevronUp, lucideEllipsis, lucidePlus, lucideTrash2 } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { AppDatePipe, formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { DEFAULT_INVENTORY_SETTINGS, InventorySettings, InventorySettingsApi } from '../../../products/data-access/inventory-settings.api';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { CashBankAccount, Party } from '../../../accounts/data-access/accounts.models';
import { today } from '../../../accounts/util/accounts.util';
import { SeriesApi } from '../../../company/series/data-access/series.api';
import { Product, ProductListItem, ProductsApi, ProductUnit, productTypeLabel } from '../../../products/data-access/products.api';
import { formatQty } from '../../../products/data-access/units.api';
import { StockApi, Store } from '../../../stock/data-access/stock.api';
import {
  LandedCostBasis, LastPurchaseRate, Purchase, PURCHASE_KINDS, PurchaseKind, PurchaseLine, PurchaseOrder, PurchasingApi, ReturnableLine, SavePurchase, SavePurchaseOrder, UnbilledGrnLine,
} from '../../data-access/purchasing.api';
import { CodeScan } from '../../../products/components/code-scan/code-scan';
import { VariantGrid, VariantQty, VariantRate } from '../../../products/components/variant-grid/variant-grid';
import { ProductLookup } from '../../../products/data-access/products.api';
import { hasVariants, scanTitle, variantCost, variantFactor, variantOf, variantOptions } from '../../../products/data-access/variants';
import { DraftPurchaseLine, lineAmounts, newPurchaseLine, round, spread } from './purchase-lines';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * One form for the four purchasing documents, told apart by the route's `kind`:
 * <ul>
 * <li>Direct (/purchases): goods and the vendor's bill (eas-accounts' purchase screen): lines with rate and discount; freight,
 * other charges and a bill discount spread into each batch's cost; what was paid on the spot.</li>
 * <li>Grn (/grns): goods only, with lot and expiry; from a purchase order (?order=) its lines still to come.</li>
 * <li>Bill (/bills): posted GRN lines of one vendor (?grn= starts from one GRN): only rate and discount are typed, plus the
 * charges, tax and payment.</li>
 * <li>Return (/returns): lines of the vendor's posted purchases and bills sent back (?from= starts from one), qty and rate typed;
 * stock goes out of the same batch.</li>
 * <li>Order (/orders): products, quantity and agreed rate; numbered on save, no stock.</li>
 * </ul>
 */
@Component({
  selector: 'app-purchase-form-page',
  imports: [ShortcutKey, 
    HlmTableImports, HlmDropdownMenuImports, AppDatePipe,
    CodeScan, VariantGrid,
    RouterLink, NgIcon, AnimateIcon, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, SelectImports,
    AppDatePicker, EmptyState, EntitySelect, FormErrorAlert, FormSection, MoneyPipe, PageHeader,
  ],
  providers: [provideIcons({ lucideCheck, lucideChevronDown, lucideChevronUp, lucideEllipsis, lucidePlus, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './purchase-form.html',
})
export class PurchaseFormPage {
  private readonly api = inject(PurchasingApi);
  private readonly stockApi = inject(StockApi);
  private readonly accountsApi = inject(AccountsApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly seriesApi = inject(SeriesApi);
  private readonly inventoryApi = inject(InventorySettingsApi);
  /** Inventory control: the lot dates show while batch expiry is on. */
  protected readonly inv = signal<InventorySettings>(DEFAULT_INVENTORY_SETTINGS);
  private readonly router = inject(Router);

  /** Set on /:id/edit. */
  readonly id = input<string | null>(null);
  /** From the route. */
  readonly kind = input<PurchaseKind | 'Order'>('Direct');
  /** ?order= on a new GRN: receive what is still to come on that purchase order. */
  readonly order = input<string | null>(null);
  /** ?grn= on a new bill: start from that GRN's unbilled lines. */
  readonly grn = input<string | null>(null);
  /** ?from= on a new return: start from that purchase or bill's lines. */
  readonly from = input<string | null>(null);

  protected readonly isOrder = computed(() => this.kind() === 'Order');
  protected readonly isGrn = computed(() => this.kind() === 'Grn');
  protected readonly isBill = computed(() => this.kind() === 'Bill');
  protected readonly isReturn = computed(() => this.kind() === 'Return');
  /** Documents with sales tax on them (the server's preview works it out). */
  private readonly hasTax = computed(() => this.hasMoney() || this.isReturn());
  /** Documents with money on them: charges, tax and what was paid. */
  protected readonly hasMoney = computed(() => this.kind() === 'Direct' || this.kind() === 'Bill');
  /** Documents that bring stock in: lot, expiry and weight slip on each line. */
  protected readonly hasLots = computed(() => this.kind() === 'Direct' || this.kind() === 'Grn');
  protected readonly noun = computed(() => (this.isOrder() ? 'purchase order' : PURCHASE_KINDS[this.kind() as PurchaseKind].noun));
  protected readonly title = computed(() => {
    const noun = this.noun();
    return `${this.id() ? 'Edit' : 'New'} ${noun === 'GRN' ? 'GRN' : noun}`;
  });
  protected readonly description = computed(() => ({
    Direct: 'As on the vendor’s bill. Freight and charges go into the cost of each batch.',
    Grn: 'What came in, as counted and weighed. Stock comes in at the rate below; the bill follows.',
    Bill: 'The vendor’s bill for goods on GRNs. A rate unlike the GRN’s goes to purchase price differences.',
    Order: 'What you ask the vendor for. No stock moves until a GRN receives it.',
    Return: 'GRN / purchase return: goods going back to the vendor from posted purchases and bills, out of the same lot and off what you owe.',
  })[this.kind()]);
  /** Return: the vendor's purchase and bill lines with some left to send back. */
  protected readonly returnable = signal<ReturnableLine[]>([]);
  protected readonly returnSources = computed<EntityOption[]>(() => {
    const taken = new Set(this.lines().map((l) => l.returnOfLineId));
    const bySource = new Map<string, { no: string; date: string; count: number }>();
    for (const r of this.returnable()) {
      if (taken.has(r.line.id)) continue;
      const s = bySource.get(r.purchaseId) ?? { no: r.purchaseNo, date: r.date, count: 0 };
      s.count++;
      bySource.set(r.purchaseId, s);
    }
    return [...bySource].map(([id, s]) => ({ id, label: s.no, hint: `${s.date} · ${s.count} ${s.count === 1 ? 'line' : 'lines'} left to return` }));
  });
  /** Bill: the vendor's GRN lines no bill has taken yet. */
  protected readonly unbilled = signal<UnbilledGrnLine[]>([]);
  protected readonly unbilledGrns = computed<EntityOption[]>(() => {
    const taken = new Set(this.lines().map((l) => l.grnLineId));
    const byGrn = new Map<string, { no: string; date: string; count: number; value: number }>();
    for (const u of this.unbilled()) {
      if (taken.has(u.line.id)) continue;
      const g = byGrn.get(u.grnId) ?? { no: u.grnNo, date: u.date, count: 0, value: 0 };
      g.count++;
      g.value += u.line.amount;
      byGrn.set(u.grnId, g);
    }
    return [...byGrn].map(([id, g]) => ({ id, label: g.no, hint: `${g.date} · ${g.count} ${g.count === 1 ? 'line' : 'lines'} · ${Math.round(g.value).toLocaleString('en-PK')}` }));
  });
  /** Order being received (GRN from ?order=), shown above the lines. */
  protected readonly sourceOrder = signal<PurchaseOrder | null>(null);

  protected readonly canPost = inject(PermissionService).can(Permissions.Purchases.Post);

  protected readonly vendors = signal<Party[]>([]);
  protected readonly stores = signal<Store[]>([]);
  protected readonly cashBank = signal<CashBankAccount[]>([]);
  protected readonly products = signal<ProductListItem[]>([]);
  protected readonly details = signal<ReadonlyMap<string, Product>>(new Map());

  protected readonly loading = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly vendorId = signal('');
  protected readonly storeId = signal('');
  protected readonly date = signal(today());
  protected readonly dueDate = signal('');
  protected readonly vendorBillNo = signal('');
  protected readonly biltyNo = signal('');
  protected readonly vehicleNo = signal('');
  protected readonly gatePassNo = signal('');
  protected readonly driverName = signal('');
  protected readonly transporter = signal('');
  protected readonly notes = signal('');
  /** Transport and notes stay folded until asked for, or while any of them is filled (an edited purchase). */
  protected readonly more = signal(false);
  protected readonly detailsFilled = computed(() =>
    !!(this.biltyNo() || this.vehicleNo() || this.gatePassNo() || this.driverName() || this.transporter() || this.notes()));
  protected readonly moreShown = computed(() => this.more() || this.detailsFilled());
  protected readonly discount = signal<number | null>(null);
  protected readonly freight = signal<number | null>(null);
  protected readonly otherCharges = signal<number | null>(null);
  protected readonly landedBasis = signal<LandedCostBasis>('Value');
  protected readonly paidAmount = signal<number | null>(null);
  protected readonly paidFromId = signal('');
  protected readonly lines = signal<DraftPurchaseLine[]>([]);
  /** The line being typed in the entry row above the table (eas-accounts style): Add puts it in the table; Edit brings a row back here. */
  protected readonly entry = signal<DraftPurchaseLine>(newPurchaseLine());
  /** The table row the entry is editing, or null for a new line. */
  protected readonly editingKey = signal<number | null>(null);
  protected readonly entryTried = signal(false);

  protected readonly submitted = signal(false);
  protected readonly pending = signal<'draft' | 'post' | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly nextNo = signal<{ text?: string; error?: string } | null>(null);

  protected readonly vendor = computed(() => this.vendors().find((v) => v.id === this.vendorId()) ?? null);
  protected readonly store = computed(() => this.stores().find((s) => s.id === this.storeId()) ?? null);
  protected readonly activeStores = computed(() => this.stores().filter((s) => s.isActive || s.id === this.storeId()));
  protected readonly multiBranch = computed(() => new Set(this.stores().map((s) => s.branchId)).size > 1);
  protected readonly vendorOptions = computed<EntityOption[]>(() =>
    this.vendors().filter((v) => v.isActive || v.id === this.vendorId()).map((v) => ({
      id: v.id, label: v.name, hint: [v.code, v.city, v.creditDays ? `${v.creditDays} days credit` : null].filter(Boolean).join(' · '),
    })));
  protected readonly productOptions = computed<EntityOption[]>(() => {
    const branch = this.store()?.branchId;
    return this.products()
      .filter((p) => p.isActive && p.type !== 'Service' && (!branch || p.branchIds.length === 0 || p.branchIds.includes(branch)))   // a service is never stocked
      .map((p) => ({ id: p.id, label: p.name, hint: `${p.sku} · ${productTypeLabel(p.type)} · ${p.baseUnitCode}` }));
  });
  protected readonly payAccounts = computed(() => this.cashBank().filter((a) => (a.isActive && !a.isFrozen) || a.id === this.paidFromId()));

  /** Every line's sums and its share of the charges, like the server works them out. */
  protected readonly sums = computed(() => {
    const rows = this.lines().map((l) => ({ ...lineAmounts(l), baseQty: this.baseQty(l) ?? 0 }));
    const subtotal = round(rows.reduce((s, r) => s + r.amount, 0), 2);
    const discount = this.discount() ?? 0;
    const extra = round((this.freight() ?? 0) + (this.otherCharges() ?? 0) - discount, 2);
    const shares = spread(rows, extra, this.landedBasis());
    const tax = this.taxTotal() ?? 0;   // the server knows the rate of the date and each product's own
    const total = round(subtotal + extra + tax, 2);
    const paid = this.paidAmount() ?? 0;
    return { rows, shares, subtotal, extra, tax, total, paid, balance: round(total - paid, 2) };
  });

  /** The body the server would get, or null while the header or a line is not complete. Not from sums(): they wait on the tax preview. */
  private readonly body = computed<SavePurchase | null>(() => {
    if (!this.vendorId() || !this.storeId() || !this.date() || this.isOrder()) return null;
    const lines = this.lines();
    if (!lines.length || lines.some((l) => this.lineProblem(l) !== null)) return null;
    const paid = this.hasMoney() ? (this.paidAmount() ?? 0) : 0;
    const money = this.hasMoney();
    return {
      kind: this.kind() as PurchaseKind,
      vendorPartyId: this.vendorId(), storeId: this.storeId(), date: this.date(), dueDate: this.dueDate() || null,
      vendorBillNo: this.vendorBillNo().trim() || null, biltyNo: this.biltyNo().trim() || null, vehicleNo: this.vehicleNo().trim() || null,
      gatePassNo: this.gatePassNo().trim() || null, driverName: this.driverName().trim() || null, transporter: this.transporter().trim() || null,
      notes: this.notes().trim() || null, discount: money ? (this.discount() ?? 0) : 0, freight: money ? (this.freight() ?? 0) : 0,
      otherCharges: money ? (this.otherCharges() ?? 0) : 0,
      landedBasis: this.landedBasis(), paidAmount: paid, paidFromAccountId: paid > 0 ? this.paidFromId() : null,
      lines: lines.map((l) => ({
        productId: l.productId, variantId: l.variantId || null, productUnitId: l.productUnitId, qty: l.qty!, rate: l.rate!,
        discountPercent: l.discountIsAmount ? null : l.discount, discountAmount: l.discountIsAmount ? (l.discount ?? 0) : null,
        batchNo: l.batchNo.trim() || null, expiry: l.expiry || null, mfgDate: l.mfgDate || null, weightSlipNo: l.weightSlipNo.trim() || null, notes: l.notes.trim() || null,
        orderLineId: l.orderLineId || null, grnLineId: l.grnLineId || null, returnOfLineId: l.returnOfLineId || null,
      })),
    };
  });

  private orderBody(): SavePurchaseOrder {
    return {
      vendorPartyId: this.vendorId(), storeId: this.storeId(), date: this.date(), expectedDate: this.dueDate() || null, notes: this.notes().trim() || null,
      lines: this.lines().map((l) => ({ productId: l.productId, variantId: l.variantId || null, productUnitId: l.productUnitId, qty: l.qty!, rate: l.rate!, notes: l.notes.trim() || null })),
    };
  }

  /** Sales tax of the bill from the server's preview; null until it answers. */
  protected readonly taxTotal = signal<number | null>(null);
  private previewTimer: ReturnType<typeof setTimeout> | undefined;
  private previewSeq = 0;

  protected readonly fmt = (v: number) => formatQty(round(v, 3));
  protected readonly storeLabel = (s: Store) => (this.multiBranch() ? `${s.name} · ${s.branchName}` : s.name);

  constructor() {
    effect(() => {
      const id = this.id();
      const kind = this.kind();
      const order = this.order();
      const grn = this.grn();
      const from = this.from();
      untracked(() => {
        if (id) return void (kind === 'Order' ? this.loadOrder(id, false) : this.loadPurchase(id));
        this.reset();
        if (order && kind === 'Grn') void this.loadOrder(order, true);
        if (grn && kind === 'Bill') void this.startBill(grn);
        if (from && kind === 'Return') void this.startReturn(from);
      });
    });
    effect(() => {
      this.date();
      this.storeId();
      untracked(() => void this.loadNextNo());
    });
    // Ask the server for the bill's tax a moment after the typing stops.
    effect(() => {
      const body = this.body();
      clearTimeout(this.previewTimer);
      const seq = ++this.previewSeq;
      if (!body || !this.hasTax()) return this.taxTotal.set(body ? 0 : null);
      this.previewTimer = setTimeout(() => void this.runPreview(body, seq), 400);
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.previewTimer));
    liveRefresh([LiveTopics.parties], () => this.loadVendors());
    liveRefresh([LiveTopics.stores], () => this.loadStores());
    liveRefresh([LiveTopics.accounts], () => this.loadCashBank());
    liveRefresh([LiveTopics.products, LiveTopics.units], () => this.loadProducts());
    liveRefresh([LiveTopics.series], () => this.loadNextNo());
    void this.loadVendors();
    void this.loadStores();
    void this.loadCashBank();
    void this.loadProducts();
    firstValueFrom(this.inventoryApi.get()).then((s) => this.inv.set(s), () => undefined);
  }

  // ------------------------------------------------------------------ header

  protected chooseVendor(id: string | null): void {
    if ((id ?? '') === this.vendorId()) return;
    this.vendorId.set(id ?? '');
    if (this.isBill()) {
      this.lines.set([]);   // a bill is of one vendor's GRNs
      void this.loadUnbilled();
    }
    if (this.isReturn()) {
      this.lines.set([]);   // a return is of one vendor's purchases
      void this.loadReturnable();
    }
  }

  /** Return: every line of the chosen purchase or bill with some left, at what is left; change the quantities to what goes back. */
  protected addReturnSource(purchaseId: string | null): void {
    if (!purchaseId) return;
    const taken = new Set(this.lines().map((l) => l.returnOfLineId));
    const rows = this.returnable().filter((r) => r.purchaseId === purchaseId && !taken.has(r.line.id));
    if (!rows.length) return;
    const store = rows[0].storeId;
    if (this.lines().length && this.lines()[0].grn?.storeId !== store) {
      toast.error(`${rows[0].purchaseNo} came into ${rows[0].storeName}`, { description: 'One return sends goods back from one store. Make another return for it.' });
      return;
    }
    this.storeId.set(store);
    this.lines.update((list) => [...list, ...rows.map((r) => returnLine(r))]);
  }

  private async loadReturnable(exceptId: string | null = null): Promise<void> {
    const vendor = this.vendorId();
    if (!vendor) return this.returnable.set([]);
    try {
      const rows = await firstValueFrom(this.api.returnable(vendor, exceptId));
      if (vendor === this.vendorId()) this.returnable.set(rows);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** A new return from one purchase or bill: its vendor, and its lines with some left. */
  private async startReturn(purchaseId: string): Promise<void> {
    try {
      const p = await firstValueFrom(this.api.purchase(purchaseId));
      this.vendorId.set(p.vendorPartyId);
      await this.loadReturnable();
      this.addReturnSource(purchaseId);
      if (!this.lines().length) this.error.set(`Everything on ${p.purchaseNo} is already sent back.`);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** Bill: every unbilled line of the chosen GRN onto the bill, at its GRN rate. */
  protected addGrn(grnId: string | null): void {
    if (!grnId) return;
    const taken = new Set(this.lines().map((l) => l.grnLineId));
    const lines = this.unbilled().filter((u) => u.grnId === grnId && !taken.has(u.line.id)).map((u) => billLine(u));
    if (!lines.length) return;
    if (!this.storeId() || this.lines().length === 0) this.storeId.set(lines[0].grn!.storeId);
    this.lines.update((list) => [...list.filter((l) => l.grnLineId || l.productId), ...lines]);
  }

  private async loadUnbilled(): Promise<void> {
    const vendor = this.vendorId();
    if (!vendor) return this.unbilled.set([]);
    try {
      const rows = await firstValueFrom(this.api.unbilled(vendor));
      if (vendor === this.vendorId()) this.unbilled.set(rows);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** The vendor's credit days, when no due date was typed. */
  protected readonly dueHint = computed(() => {
    const days = this.vendor()?.creditDays;
    if (this.dueDate() || !days) return null;
    const d = new Date(`${this.date()}T00:00:00`);
    d.setDate(d.getDate() + days);
    return `${days} days credit: due ${d.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }).replace(/ /g, '-')}`;
  });

  // ------------------------------------------------------------------ lines

  protected patch(key: number, change: Partial<DraftPurchaseLine>): void {
    if (key === this.entry().key) return this.entry.update((l) => ({ ...l, ...change }));
    this.lines.update((list) => list.map((l) => (l.key === key ? { ...l, ...change } : l)));
  }

  private lineOf(key: number | null): DraftPurchaseLine | null {
    return key === this.entry().key ? this.entry() : (this.lines().find((l) => l.key === key) ?? null);
  }

  /** The entry row into the table (or back onto the row it edits). False, with its problem shown, when it is not complete. */
  protected addEntry(): boolean {
    const line = this.entry();
    this.entryTried.set(true);
    if (this.lineProblem(line)) return false;
    const editing = this.editingKey();
    this.lines.update((list) => (editing === null ? [...list, line] : list.map((l) => (l.key === editing ? { ...line, key: editing } : l))));
    this.clearEntry();
    setTimeout(() => document.getElementById(`line-product-${this.entry().key}`)?.focus());
    return true;
  }

  protected clearEntry(): void {
    this.entry.set(newPurchaseLine());
    this.editingKey.set(null);
    this.entryTried.set(false);
  }

  /** A table row back into the entry row to change it; Add puts it back in its place. */
  protected editLine(key: number): void {
    const line = this.lines().find((l) => l.key === key);
    if (!line) return;
    this.entry.set({ ...line, key: newPurchaseLine().key });   // own key: the row keeps its own until Add
    this.editingKey.set(key);
    this.entryTried.set(false);
    setTimeout(() => document.getElementById(`line-qty-${this.entry().key}`)?.focus());
  }

  protected lineAmount(line: DraftPurchaseLine): number {
    return lineAmounts(line).amount;
  }

  /** Total quantity in the table, only when every line is in the same unit (else adding them means nothing). */
  protected readonly qtyTotal = computed(() => {
    const lines = this.lines();
    const codes = new Set(lines.map((l) => this.unit(l)?.code ?? ''));
    if (codes.size !== 1 || codes.has('')) return '';
    return `${this.fmt(lines.reduce((s, l) => s + (l.qty ?? 0), 0))} ${[...codes][0]}`;
  });

  protected productName(line: DraftPurchaseLine): string {
    return this.details().get(line.productId)?.name ?? this.products().find((p) => p.id === line.productId)?.name ?? '';
  }

  protected variantName(line: DraftPurchaseLine): string {
    return line.variantId ? (this.variantOptionsOf(line).find((o) => o.id === line.variantId)?.label ?? '') : '';
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value >= 0 ? value : null;
  }

  protected remove(key: number): void {
    if (this.editingKey() === key) this.clearEntry();
    this.lines.update((list) => list.filter((l) => l.key !== key));
  }

  /** The vendor's last posted rates, per `${vendor}:${product}`: a new line starts at them (order, GRN, purchase). */
  private readonly lastRates = signal<ReadonlyMap<string, LastPurchaseRate[]>>(new Map());

  private async ensureLastRates(productId: string): Promise<void> {
    const vendor = this.vendorId();
    const key = `${vendor}:${productId}`;
    if (!vendor || this.isBill() || this.isReturn() || this.lastRates().has(key)) return;
    try {
      const rates = await firstValueFrom(this.api.lastRates(vendor, productId));
      this.lastRates.update((m) => new Map(m).set(key, rates));
    } catch {
      // no last rate: the item master's cost stays the default
    }
  }

  /** The vendor's last rate of this product in this colour / size and unit, if it was bought from them before. */
  protected lastRate(line: Pick<DraftPurchaseLine, 'productId' | 'variantId' | 'productUnitId'>): LastPurchaseRate | null {
    const product = this.details().get(line.productId);
    const variantId = line.variantId || product?.variants.find((v) => v.isDefault)?.id;
    return this.lastRates().get(`${this.vendorId()}:${line.productId}`)?.find((r) => r.variantId === variantId && r.productUnitId === line.productUnitId) ?? null;
  }

  protected async pickProduct(key: number, productId: string | null): Promise<void> {
    this.patch(key, { productId: productId ?? '', variantId: '', productUnitId: '' });
    if (!productId) return;
    const [product] = await Promise.all([this.ensureProduct(productId), this.ensureLastRates(productId)]);
    const line = this.lineOf(key);
    if (!product || line?.productId !== productId) return;
    // Item master "Scan required": the line takes it only from its barcode.
    if (product.scanRequired) {
      this.patch(key, { productId: '' });
      toast.error(`${product.name} is added by scanning its barcode`, { description: 'Use the scan box above the lines.' });
      return;
    }
    const unit = product.units.find((u) => u.isActive && u.isPurchaseDefault) ?? product.units.find((u) => u.isBase);
    const last = unit ? this.lastRate({ productId, variantId: '', productUnitId: unit.id })?.rate : undefined;
    this.patch(key, { productUnitId: unit?.id ?? '', rate: line.rate ?? last ?? product.costRate ?? null });
  }

  protected hasVariants(line: DraftPurchaseLine): boolean {
    return hasVariants(this.details().get(line.productId));
  }

  protected variantOptionsOf(line: DraftPurchaseLine): EntityOption[] {
    return variantOptions(this.details().get(line.productId));
  }

  /** A colour / size: the vendor's last rate of it, else its own cost, fills the rate while the rate is still a default one. */
  protected pickVariant(line: DraftPurchaseLine, variantId: string | null): void {
    const product = this.details().get(line.productId);
    const unit = this.unit(line);
    const before = product && unit ? (this.lastRate(line)?.rate ?? variantCost(product, unit, variantOf(product, line.variantId))) : null;
    const next = { ...line, variantId: variantId ?? '' };
    const after = product && unit ? (this.lastRate(next)?.rate ?? variantCost(product, unit, variantOf(product, next.variantId))) : null;
    this.patch(line.key, { variantId: next.variantId, rate: line.rate === null || line.rate === before || line.rate === product?.costRate ? (after ?? line.rate) : line.rate });
  }

  /** A scanned or typed code: one more of it on its line, else a new line. */
  protected async scanned(hit: ProductLookup): Promise<void> {
    const product = await this.ensureProduct(hit.productId);
    if (!product) return;
    const variantId = hit.isDefault ? '' : hit.variantId;
    const unit = (hit.productUnitId ? product.units.find((u) => u.id === hit.productUnitId) : undefined) ?? product.units.find((u) => u.isActive && u.isPurchaseDefault) ?? product.units.find((u) => u.isBase);
    const same = this.lines().find((l) => l.productId === hit.productId && l.variantId === variantId && l.productUnitId === unit?.id);
    if (same) return this.patch(same.key, { qty: (same.qty ?? 0) + 1 });
    const rate = unit ? (variantCost(product, unit, variantOf(product, variantId)) ?? product.costRate) : product.costRate;
    this.lines.update((list) => [...list, newPurchaseLine({ productId: hit.productId, variantId, productUnitId: unit?.id ?? '', qty: 1, rate: rate ?? null })]);
    toast.success(scanTitle(hit));
  }

  /** The line whose colour × size grid is open. */
  protected readonly gridKey = signal<number | null>(null);
  protected readonly gridLine = computed(() => this.lineOf(this.gridKey()));

  /** One line per colour / size typed in the grid, in place of the line it was opened from. */
  /** Lines in the table of the grid's product and unit: the grid opens filled with them. */
  private readonly gridSame = computed(() => {
    const g = this.gridLine();
    return g ? (l: DraftPurchaseLine) => l.productId === g.productId && l.productUnitId === g.productUnitId && !l.grnLineId : null;
  });
  protected readonly gridCurrent = computed<VariantQty[]>(() => {
    const same = this.gridSame();
    return same ? this.lines().filter((l) => same(l) && l.variantId && l.qty).map((l) => ({ variantId: l.variantId, qty: l.qty!, rate: l.rate })) : [];
  });

  /** Where each colour's rate starts: a rate typed on the line wins, then the vendor's last rate, then the colour's own cost, then the product's. */
  protected readonly gridRates = (variantId: string): VariantRate => {
    const line = this.gridLine();
    const product = line ? this.details().get(line.productId) : undefined;
    const unit = line ? this.unit(line) : null;
    if (!line || !product || !unit) return { rate: line?.rate ?? null, source: '' };
    const defaults = [variantCost(product, unit, null), variantCost(product, unit, variantOf(product, line.variantId)), this.lastRate(line)?.rate ?? null];
    if (line.rate !== null && !defaults.includes(line.rate)) return { rate: line.rate, source: 'Typed on the line' };
    const last = this.lastRate({ productId: line.productId, variantId, productUnitId: unit.id });
    if (last) return { rate: last.rate, source: `Last bought ${formatAppDate(last.date)}` };
    const variant = variantOf(product, variantId);
    if (variant?.costRate !== null && variant?.costRate !== undefined) return { rate: variantCost(product, unit, variant), source: 'Its own cost (item master)' };
    if (product.costRate !== null && product.costRate !== undefined) return { rate: variantCost(product, unit, variant), source: 'Product cost (item master)' };
    return { rate: line.rate, source: line.rate === null ? 'No cost in the item master: type it' : 'Typed on the line' };
  };

  /** The grid's quantities in place of the lines of that product and unit: changed ones keep their lot and notes, a blank one goes. */
  protected gridAdded(rows: VariantQty[]): void {
    const line = this.gridLine();
    const same = this.gridSame();
    this.gridKey.set(null);
    if (!line || !same || !this.details().get(line.productId)) return;
    const existing = this.lines().filter(same);
    const { key: _key, ...rest } = line;
    const fresh = rows.filter((r) => !existing.some((l) => l.variantId === r.variantId)).length;
    const next = rows.map((r) => {
      const old = existing.find((l) => l.variantId === r.variantId);
      // a typed lot no is one batch: it cannot go on several colours at once
      return old ? { ...old, qty: r.qty, rate: r.rate ?? old.rate } : newPurchaseLine({ ...rest, variantId: r.variantId, qty: r.qty, rate: r.rate ?? null, batchNo: fresh > 1 ? '' : rest.batchNo });
    });
    this.lines.update((list) => {
      const first = list.findIndex(same);
      const kept = list.filter((l) => !same(l));
      const at = first < 0 ? kept.length : list.slice(0, first).filter((l) => !same(l)).length;
      return [...kept.slice(0, at), ...next, ...kept.slice(at)];
    });
    if (line.key === this.entry().key || existing.some((l) => l.key === this.editingKey())) this.clearEntry();
  }

  protected unitsOf(line: DraftPurchaseLine): ProductUnit[] {
    return this.details().get(line.productId)?.units.filter((u) => u.isActive || u.id === line.productUnitId) ?? [];
  }

  protected unit(line: DraftPurchaseLine): ProductUnit | null {
    return this.unitsOf(line).find((u) => u.id === line.productUnitId) ?? null;
  }

  protected baseCode(line: DraftPurchaseLine): string {
    return this.details().get(line.productId)?.baseUnitCode ?? '';
  }

  protected baseQty(line: DraftPurchaseLine): number | null {
    if (line.returnOfLineId && line.grn) return line.qty === null ? null : round(line.qty * (line.grn.factor ?? 1), 3);
    if (line.grn) return line.grn.baseQty;
    const unit = this.unit(line);
    const product = this.details().get(line.productId);
    if (!unit || !product || line.qty === null) return null;
    return round(line.qty * variantFactor(product, unit, variantOf(product, line.variantId)), 3);
  }

  /** Cost per base unit the batch will get: (amount + share) / base qty. */
  protected unitCost(index: number): number | null {
    const s = this.sums();
    const row = s.rows[index];
    return row && row.baseQty > 0 ? round((row.amount + s.shares[index]) / row.baseQty, 4) : null;
  }

  protected lineProblem(line: DraftPurchaseLine): string | null {
    if (line.returnOfLineId && line.grn) {
      if (line.qty === null || line.qty <= 0) return 'Enter the quantity sent back.';
      if (line.qty > (line.grn.left ?? 0)) return `Only ${this.fmt(line.grn.left ?? 0)} ${line.grn.unitCode ?? ''} left to send back.`;
      return line.rate === null ? 'Enter the rate.' : null;
    }
    if (line.grn) return line.rate === null ? 'Enter the rate.' : null;
    if (!line.productId) return 'Choose a product.';
    if (!line.variantId && this.hasVariants(line)) return 'Choose the colour or size.';
    if (!line.productUnitId) return 'Choose a unit.';
    if (line.qty === null || line.qty <= 0) return 'Enter the quantity.';
    if (line.rate === null) return 'Enter the rate.';
    const a = lineAmounts(line);
    if (!line.discountIsAmount && (line.discount ?? 0) > 100) return 'The discount cannot be over 100%.';
    if (a.discount > a.gross) return 'The discount is more than the line.';
    return null;
  }

  // ------------------------------------------------------------------ save

  private async runPreview(body: SavePurchase, seq: number): Promise<void> {
    try {
      const result = await firstValueFrom(this.api.preview(body));
      if (seq === this.previewSeq) this.taxTotal.set(result.taxTotal);
    } catch {
      if (seq === this.previewSeq) this.taxTotal.set(null);   // save shows the real reason
    }
  }

  protected async save(post: boolean): Promise<void> {
    if (this.pending()) return;
    this.submitted.set(true);
    this.error.set(null);
    if (!this.vendorId() || !this.storeId() || !this.date()) return this.error.set('Choose the vendor and the store, and enter the date.');
    // A line still in the entry row counts once it is complete; half typed, it stops the save.
    if (!this.isBill() && !this.isReturn() && this.entry().productId && !this.addEntry()) return this.error.set('Finish the line being entered, or clear it.');
    const lines = this.lines();
    if (!lines.length) {
      return this.error.set(this.isBill() ? 'Add the GRN lines this bill is for.' : this.isReturn() ? 'Add the purchase lines going back.' : 'Add at least one product.');
    }
    const bad = lines.findIndex((l) => this.lineProblem(l) !== null);
    if (bad >= 0) return this.error.set(`Line ${bad + 1}: ${this.lineProblem(lines[bad])}`);
    const s = this.sums();
    if ((this.discount() ?? 0) > s.subtotal) return this.error.set('The bill discount cannot be more than the lines’ total.');
    if (s.paid > s.total) return this.error.set('Paid now cannot be more than the bill total.');
    if (s.paid > 0 && !this.paidFromId()) return this.error.set('Choose the cash or bank account it was paid from.');

    if (this.isOrder()) return this.saveOrder();
    const body = this.body();
    if (!body) return;
    this.pending.set(post ? 'post' : 'draft');
    try {
      const id = this.id();
      const base = PURCHASE_KINDS[body.kind].base;
      let saved: Purchase;
      if (id) {
        saved = await firstValueFrom(this.api.update(id, body));
        if (post) saved = await firstValueFrom(this.api.post(id));
      } else {
        saved = await firstValueFrom(this.api.create(body, post));
      }
      const posted = { Bill: '', Return: ': goods out of stock, the vendor debited' }[body.kind as string] ?? ' into stock';
      toast.success(post ? `${saved.purchaseNo} posted${posted}` : 'Draft saved');
      await this.router.navigate([base, saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(null);
    }
  }

  private async saveOrder(): Promise<void> {
    this.pending.set('post');
    try {
      const id = this.id();
      const saved = await firstValueFrom(id ? this.api.updateOrder(id, this.orderBody()) : this.api.createOrder(this.orderBody()));
      toast.success(id ? `${saved.orderNo} saved` : `${saved.orderNo} made`);
      await this.router.navigate(['/app/purchasing/orders', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(null);
    }
  }

  protected cancel(): void {
    const id = this.id();
    const base = this.isOrder() ? '/app/purchasing/orders' : PURCHASE_KINDS[this.kind() as PurchaseKind].base;
    void this.router.navigate(id ? [base, id] : [base]);
  }

  // ------------------------------------------------------------------ loading

  private reset(): void {
    this.lines.set([]);
    this.clearEntry();
    this.sourceOrder.set(null);
    this.submitted.set(false);
    this.error.set(null);
  }

  private async loadPurchase(id: string): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    try {
      const p = await firstValueFrom(this.api.purchase(id));
      if (p.status !== 'Draft') {
        this.loadError.set(`${p.purchaseNo} is ${p.status.toLowerCase()}: only drafts can be changed.`);
        return;
      }
      if (p.kind !== this.kind()) {
        await this.router.navigate([PURCHASE_KINDS[p.kind].base, p.id, 'edit'], { replaceUrl: true });
        return;
      }
      if (p.kind === 'Bill') {
        this.vendorId.set(p.vendorPartyId);
        await this.loadUnbilled();
      }
      if (p.kind === 'Return') {
        this.vendorId.set(p.vendorPartyId);
        await this.loadReturnable(p.id);
      }
      await Promise.all(p.lines.map((l) => this.ensureProduct(l.productId)));
      this.vendorId.set(p.vendorPartyId);
      this.storeId.set(p.storeId);
      this.date.set(p.date);
      this.dueDate.set(p.dueDate ?? '');
      this.vendorBillNo.set(p.vendorBillNo ?? '');
      this.biltyNo.set(p.biltyNo ?? '');
      this.vehicleNo.set(p.vehicleNo ?? '');
      this.gatePassNo.set(p.gatePassNo ?? '');
      this.driverName.set(p.driverName ?? '');
      this.transporter.set(p.transporter ?? '');
      this.notes.set(p.notes ?? '');
      this.discount.set(p.discount || null);
      this.freight.set(p.freight || null);
      this.otherCharges.set(p.otherCharges || null);
      this.landedBasis.set(p.landedBasis);
      this.paidAmount.set(p.paidAmount || null);
      this.paidFromId.set(p.paidFromAccountId ?? '');
      const sources = new Map(this.returnable().map((r) => [r.line.id, r]));
      this.lines.set(p.lines.map((l) => p.kind === 'Return' ? returnLine(sources.get(l.returnOfLineId ?? '') ?? {
          purchaseId: '', purchaseNo: l.returnOfNo ?? '', date: p.date, storeId: p.storeId, storeName: p.storeName, returned: 0, line: { ...l, id: l.returnOfLineId ?? '' },
        }, l.qty, l.rate) : p.kind === 'Bill' ? { ...billLine({ grnId: '', grnNo: l.grnNo ?? '', date: p.date, storeId: p.storeId, storeName: p.storeName, line: l }), rate: l.rate,
        discount: l.discountPercent ? l.discountPercent : l.discountAmount || null, discountIsAmount: !l.discountPercent && l.discountAmount > 0 } : newPurchaseLine({
        productId: l.productId, orderLineId: l.orderLineId ?? '', variantId: this.details().get(l.productId)?.variants.find((v) => v.id === l.variantId)?.isDefault === false ? l.variantId : '',
        productUnitId: l.productUnitId, qty: l.qty, rate: l.rate,
        discount: l.discountPercent ? l.discountPercent : l.discountAmount || null, discountIsAmount: !l.discountPercent && l.discountAmount > 0,
        batchNo: l.batchNo ?? '', expiry: l.expiry ?? '', mfgDate: l.mfgDate ?? '', weightSlipNo: l.weightSlipNo ?? '', notes: l.notes ?? '',
      })));
    } catch (error) {
      this.loadError.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  /** A purchase order to edit (asEdit false: to receive on, as a new GRN with what is still to come). */
  private async loadOrder(id: string, receive: boolean): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    try {
      const o = await firstValueFrom(this.api.order(id));
      if (!receive && !o.canChange) {
        this.loadError.set(`Goods are received on ${o.orderNo}, so it cannot be changed. Close it, or order the rest on a new one.`);
        return;
      }
      if (receive && o.status !== 'Open') {
        this.loadError.set(`${o.orderNo} is closed. Open it again to receive on it.`);
        return;
      }
      const lines = receive ? o.lines.filter((l) => l.remainingQty > 0) : o.lines;
      await Promise.all(lines.map((l) => this.ensureProduct(l.productId)));
      this.vendorId.set(o.vendorPartyId);
      this.storeId.set(o.storeId);
      if (receive) {
        this.sourceOrder.set(o);
      } else {
        this.date.set(o.date);
        this.dueDate.set(o.expectedDate ?? '');
        this.notes.set(o.notes ?? '');
      }
      this.lines.set(lines.length ? lines.map((l) => newPurchaseLine({
        productId: l.productId, variantId: this.details().get(l.productId)?.variants.find((v) => v.id === l.variantId)?.isDefault === false ? l.variantId : '',
        productUnitId: l.productUnitId, qty: receive ? l.remainingQty : l.qty, rate: l.rate, notes: receive ? '' : (l.notes ?? ''),
        orderLineId: receive ? l.id : '',
      })) : []);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  /** A new bill from one GRN: its vendor, and its lines no bill has taken. */
  private async startBill(grnId: string): Promise<void> {
    try {
      const g = await firstValueFrom(this.api.purchase(grnId));
      this.vendorId.set(g.vendorPartyId);
      this.storeId.set(g.storeId);
      await this.loadUnbilled();
      this.addGrn(grnId);
      if (!this.lines().length) this.error.set(`Every line of ${g.purchaseNo} is already on a bill.`);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadVendors(): Promise<void> {
    try {
      this.vendors.set(await firstValueFrom(this.accountsApi.parties('Vendor')));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadStores(): Promise<void> {
    try {
      const stores = await firstValueFrom(this.stockApi.stores());
      this.stores.set(stores);
      if (!this.storeId() && !this.id()) {
        const first = stores.find((s) => s.isActive && s.kind === 'Raw') ?? stores.find((s) => s.isActive);
        if (first) this.storeId.set(first.id);
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadCashBank(): Promise<void> {
    try {
      this.cashBank.set((await firstValueFrom(this.accountsApi.cashBank())).accounts);
    } catch {
      this.cashBank.set([]);   // without cash & bank rights the purchase is on credit only
    }
  }

  private async loadProducts(): Promise<void> {
    try {
      this.products.set(await firstValueFrom(this.productsApi.list(false)));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** Inventory control: a new lot of a batch-tracked item needs its expiry. */
  protected expiryRequired(line: DraftPurchaseLine): boolean {
    return this.inv().batchExpiryEnabled && this.inv().expiryRequired && !!this.details().get(line.productId)?.isBatchTracked;
  }

  private async ensureProduct(id: string): Promise<Product | null> {
    const known = this.details().get(id);
    if (known) return known;
    try {
      const product = await firstValueFrom(this.productsApi.get(id));
      this.details.update((m) => new Map(m).set(id, product));
      return product;
    } catch {
      return null;
    }
  }

  private async loadNextNo(): Promise<void> {
    const branchId = untracked(this.store)?.branchId ?? null;
    const date = untracked(this.date);
    if (!date) return this.nextNo.set(null);
    try {
      const preview = await firstValueFrom(this.seriesApi.next(this.isOrder() ? 'PO' : PURCHASE_KINDS[this.kind() as PurchaseKind].series, branchId, date));
      this.nextNo.set({ text: preview.text });
    } catch (error) {
      this.nextNo.set({ error: problemMessage(error) });
    }
  }
}

/**
 * A return line from a purchase or bill line: unit and lot fixed, all that is left to start from (or the draft's own qty), at the
 * line's rate after its discount.
 */
function returnLine(r: ReturnableLine, qty?: number, rate?: number): DraftPurchaseLine {
  const l: PurchaseLine = r.line;
  const left = round(l.qty - r.returned, 3);
  const net = l.qty ? round(l.amount / l.qty, 4) : l.rate;
  return newPurchaseLine({
    productId: l.productId, variantId: l.variantId, productUnitId: l.productUnitId, qty: qty ?? left, rate: rate ?? net, returnOfLineId: l.id, batchNo: l.batchNo ?? '',
    grn: {
      no: r.purchaseNo, product: l.variantName ? `${l.productName} · ${l.variantName}` : l.productName, qtyText: `${formatQty(left)} ${l.unitCode}`, rate: net,
      baseQty: l.baseQty, baseUnitCode: l.baseUnitCode, storeId: r.storeId, left, factor: l.factor, unitCode: l.unitCode,
    },
  });
}

/** A bill line from a GRN line: qty, unit and lot fixed, its GRN rate to start from. */
function billLine(u: UnbilledGrnLine): DraftPurchaseLine {
  const l: PurchaseLine = u.line;
  const qty = l.unitCode === l.baseUnitCode ? `${formatQty(l.qty)} ${l.unitCode}` : `${formatQty(l.qty)} ${l.unitCode} (${formatQty(l.baseQty)} ${l.baseUnitCode})`;
  return newPurchaseLine({
    productId: l.productId, variantId: l.variantId, productUnitId: l.productUnitId, qty: l.qty, rate: l.grnRate ?? l.rate, grnLineId: l.grnLineId ?? l.id,
    batchNo: l.batchNo ?? '',
    grn: {
      no: u.grnNo, product: l.variantName ? `${l.productName} · ${l.variantName}` : l.productName, qtyText: qty, rate: l.grnRate ?? l.rate,
      baseQty: l.baseQty, baseUnitCode: l.baseUnitCode, storeId: u.storeId,
    },
  });
}
