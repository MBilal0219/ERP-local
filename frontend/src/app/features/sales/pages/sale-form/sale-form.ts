import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown, lucideChevronUp, lucidePlus, lucideTrash2, lucideTriangleAlert } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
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
import { StockApi, StockBatchRow, Store } from '../../../stock/data-access/stock.api';
import { PRICE_LISTS, PriceList, PricePolicyLookup, Sale, SalePreview, SalesApi, SaveSale } from '../../data-access/sales.api';
import { CodeScan } from '../../../products/components/code-scan/code-scan';
import { ProductLookup } from '../../../products/data-access/products.api';
import { hasVariants, scanTitle, variantFactor, variantOf, variantOptions, variantPrice } from '../../../products/data-access/variants';
import { DraftSaleLine, lineAmounts, newSaleLine, round } from './sale-lines';

type SaleKind = 'credit' | 'walkin';

/**
 * /app/sales/invoices/new and /:id/edit — a sale invoice (eas-accounts' sale screen, without the fabric parts): a customer
 * on credit or a walk-in paying cash; a price list that fills each line's rate; lines out of a store, FIFO or from a chosen
 * batch; freight and a bill discount; money received now. While typing, the server works out each line's cost and profit
 * and warns about short stock, the credit limit and selling below cost. Save as a draft, or save and post.
 */
@Component({
  selector: 'app-sale-form-page',
  imports: [
    RouterLink, NgIcon, AnimateIcon, HlmAlertImports, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports,
    HlmToggleGroupImports, SelectImports, AppDatePicker, CodeScan, EmptyState, EntitySelect, FormErrorAlert, FormSection, MoneyPipe, PageHeader,
  ],
  providers: [provideIcons({ lucideChevronDown, lucideChevronUp, lucidePlus, lucideTrash2, lucideTriangleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sale-form.html',
})
export class SaleFormPage {
  private readonly api = inject(SalesApi);
  private readonly stockApi = inject(StockApi);
  private readonly accountsApi = inject(AccountsApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly seriesApi = inject(SeriesApi);
  private readonly router = inject(Router);

  /** Set on /:id/edit. */
  readonly id = input<string | null>(null);

  protected readonly canPost = inject(PermissionService).can(Permissions.Sales.Post);
  protected readonly priceLists = PRICE_LISTS;

  protected readonly customers = signal<Party[]>([]);
  protected readonly stores = signal<Store[]>([]);
  protected readonly cashBank = signal<CashBankAccount[]>([]);
  protected readonly products = signal<ProductListItem[]>([]);
  protected readonly details = signal<ReadonlyMap<string, Product>>(new Map());
  /** Batches with stock, by `${productId}|${storeId}`. */
  protected readonly batches = signal<ReadonlyMap<string, StockBatchRow[]>>(new Map());

  protected readonly loading = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly kind = signal<SaleKind>('credit');
  protected readonly customerId = signal('');
  protected readonly walkInName = signal('');
  protected readonly walkInPhone = signal('');
  protected readonly storeId = signal('');
  protected readonly date = signal(today());
  protected readonly priceList = signal<PriceList>('Retail');
  protected readonly dueDate = signal('');
  protected readonly customerRef = signal('');
  protected readonly biltyNo = signal('');
  protected readonly vehicleNo = signal('');
  protected readonly notes = signal('');
  /** Ref, transport and notes stay folded until asked for, or while any of them is filled (an edited invoice). */
  protected readonly more = signal(false);
  protected readonly detailsFilled = computed(() => !!(this.customerRef() || this.biltyNo() || this.vehicleNo() || this.notes()));
  protected readonly moreShown = computed(() => this.more() || this.detailsFilled());
  protected readonly discount = signal<number | null>(null);
  protected readonly freight = signal<number | null>(null);
  protected readonly receivedAmount = signal<number | null>(null);
  protected readonly receivedId = signal('');
  protected readonly lines = signal<DraftSaleLine[]>([newSaleLine()]);
  /** The customer's price policy in force on the invoice date (null: walk-in, no customer, or none). */
  protected readonly policy = signal<PricePolicyLookup | null>(null);
  protected readonly policyHint = computed(() => {
    const p = this.policy();
    if (!p?.versionNo || !p.effectiveDate) return null;
    const from = new Date(`${p.effectiveDate}T00:00:00`).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }).replace(/ /g, '-');
    return `Price policy V${p.versionNo} · from ${from}${p.allowManualRate ? '' : ' · fixed rates'}`;
  });

  protected readonly submitted = signal(false);
  protected readonly pending = signal<'draft' | 'post' | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly nextNo = signal<{ text?: string; error?: string } | null>(null);
  protected readonly preview = signal<SalePreview | null>(null);
  protected readonly previewing = signal(false);

  protected readonly walkIn = computed(() => this.kind() === 'walkin');
  protected readonly customer = computed(() => this.customers().find((c) => c.id === this.customerId()) ?? null);
  protected readonly store = computed(() => this.stores().find((s) => s.id === this.storeId()) ?? null);
  protected readonly activeStores = computed(() => this.stores().filter((s) => s.isActive || s.id === this.storeId()));
  protected readonly multiBranch = computed(() => new Set(this.stores().map((s) => s.branchId)).size > 1);
  protected readonly customerOptions = computed<EntityOption[]>(() =>
    this.customers().filter((c) => c.isActive || c.id === this.customerId()).map((c) => ({
      id: c.id, label: c.name, hint: [c.code, c.city, c.creditDays ? `${c.creditDays} days credit` : null].filter(Boolean).join(' · '),
    })));
  protected readonly productOptions = computed<EntityOption[]>(() => {
    const branch = this.store()?.branchId;
    return this.products()
      .filter((p) => p.isActive && (!branch || p.branchIds.length === 0 || p.branchIds.includes(branch)))
      .map((p) => ({ id: p.id, label: p.name, hint: `${p.sku} · ${productTypeLabel(p.type)} · ${p.baseUnitCode}` }));
  });
  protected readonly receiveAccounts = computed(() => this.cashBank().filter((a) => (a.isActive && !a.isFrozen) || a.id === this.receivedId()));

  /** The invoice's sums, like the server works them out (SaleService.FillAsync). */
  protected readonly sums = computed(() => {
    const rows = this.lines().map((l) => lineAmounts(l));
    const subtotal = round(rows.reduce((s, r) => s + r.amount, 0), 2);
    const discount = this.discount() ?? 0;
    const freight = this.freight() ?? 0;
    const tax = this.preview()?.taxTotal ?? 0;   // the server knows the rate of the date and each product's own
    const total = round(subtotal - discount + freight + tax, 2);
    const received = this.walkIn() ? total : (this.receivedAmount() ?? 0);
    const before = this.walkIn() ? null : (this.customer()?.balance ?? null);
    return { rows, subtotal, discount, freight, tax, total, received, before, after: before === null ? null : round(before + total - received, 2) };
  });

  protected readonly overLimit = computed(() => {
    const limit = this.customer()?.creditLimit;
    const after = this.sums().after;
    return !!limit && after !== null && after > limit;
  });

  protected readonly fmt = (v: number) => formatQty(round(v, 3));
  protected readonly storeLabel = (s: Store) => (this.multiBranch() ? `${s.name} · ${s.branchName}` : s.name);

  /** The body the server would get, or null while the header or a line is not complete. */
  private readonly body = computed<SaveSale | null>(() => {
    const walkIn = this.walkIn();
    if ((!walkIn && !this.customerId()) || !this.storeId() || !this.date()) return null;
    const lines = this.lines();
    if (lines.some((l) => this.lineProblem(l) !== null)) return null;
    // Not from sums(): they wait on the preview, which waits on this body. A walk-in pays the server's total.
    const received = walkIn ? 0 : (this.receivedAmount() ?? 0);
    return {
      customerPartyId: walkIn ? null : this.customerId(),
      walkInName: walkIn ? this.walkInName().trim() || null : null,
      walkInPhone: walkIn ? this.walkInPhone().trim() || null : null,
      storeId: this.storeId(), date: this.date(), priceList: this.priceList(),
      dueDate: walkIn ? null : this.dueDate() || null,
      customerRef: this.customerRef().trim() || null, biltyNo: this.biltyNo().trim() || null, vehicleNo: this.vehicleNo().trim() || null,
      notes: this.notes().trim() || null, discount: this.discount() ?? 0, freight: this.freight() ?? 0,
      receivedAmount: received, receivedAccountId: walkIn || received > 0 ? this.receivedId() || null : null,
      lines: lines.map((l) => ({
        productId: l.productId, variantId: l.variantId || null, productUnitId: l.productUnitId, qty: l.qty!, rate: l.rate!,
        discountPercent: l.discountIsAmount ? null : l.discount, discountAmount: l.discountIsAmount ? (l.discount ?? 0) : null,
        batchId: l.batchId || null, notes: l.notes.trim() || null,
      })),
    };
  });

  private previewTimer: ReturnType<typeof setTimeout> | undefined;
  private previewSeq = 0;

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => (id ? void this.loadSale(id) : this.reset()));
    });
    effect(() => {
      this.date();
      this.storeId();
      untracked(() => void this.loadNextNo());
    });
    // The customer's price policy on the invoice date: listed items take its rate.
    effect(() => {
      const party = this.walkIn() ? '' : this.customerId();
      const date = this.date();
      untracked(() => void this.loadPolicy(party, date));
    });
    // Each product's batches in the chosen store, for the batch picker.
    effect(() => {
      const store = this.storeId();
      const ids = [...new Set(this.lines().map((l) => l.productId).filter(Boolean))];
      this.batches();   // cleared when stock moves: fetch again
      untracked(() => ids.forEach((p) => void this.ensureBatches(p, store)));
    });
    // Ask the server what posting would do, a moment after the typing stops.
    effect(() => {
      const body = this.body();
      clearTimeout(this.previewTimer);
      const seq = ++this.previewSeq;
      if (!body) {
        this.preview.set(null);
        return;
      }
      this.previewTimer = setTimeout(() => void this.runPreview(body, seq), 400);
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.previewTimer));
    liveRefresh([LiveTopics.parties], () => this.loadCustomers());
    liveRefresh([LiveTopics.stores], () => this.loadStores());
    liveRefresh([LiveTopics.accounts], () => this.loadCashBank());
    liveRefresh([LiveTopics.products, LiveTopics.units], () => this.loadProducts());
    liveRefresh([LiveTopics.stock], () => this.batches.set(new Map()));
    liveRefresh([LiveTopics.series], () => this.loadNextNo());
    void this.loadCustomers();
    void this.loadStores();
    void this.loadCashBank();
    void this.loadProducts();
  }

  // ------------------------------------------------------------------ header

  protected setKind(value: unknown): void {
    if (value !== 'credit' && value !== 'walkin') return;   // the group cannot be emptied
    this.kind.set(value);
    if (value === 'walkin') this.receivedAmount.set(null);
  }

  protected chooseCustomer(id: string | null): void {
    this.customerId.set(id ?? '');
  }

  protected setPriceList(value: unknown): void {
    const list = PRICE_LISTS.find((p) => p.value === value)?.value;
    if (!list) return;
    this.priceList.set(list);
    this.lines.update((all) => all.map((l) => (l.rateTyped ? l : { ...l, rate: this.listRate(l, l.productUnitId) ?? l.rate })));
  }

  protected setStore(id: string | null): void {
    this.storeId.set(id ?? '');
    this.lines.update((all) => all.map((l) => (l.batchId ? { ...l, batchId: '' } : l)));
  }

  /** The customer's credit days, when no due date was typed. */
  protected readonly dueHint = computed(() => {
    const days = this.customer()?.creditDays;
    if (this.dueDate() || !days) return null;
    const d = new Date(`${this.date()}T00:00:00`);
    d.setDate(d.getDate() + days);
    return `${days} days credit: due ${d.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }).replace(/ /g, '-')}`;
  });

  // ------------------------------------------------------------------ lines

  protected patch(key: number, change: Partial<DraftSaleLine>): void {
    this.lines.update((list) => list.map((l) => (l.key === key ? { ...l, ...change } : l)));
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value >= 0 ? value : null;
  }

  protected add(): void {
    this.lines.update((list) => [...list, newSaleLine()]);
  }

  protected remove(key: number): void {
    this.lines.update((list) => (list.length > 1 ? list.filter((l) => l.key !== key) : [newSaleLine()]));
  }

  protected async pickProduct(key: number, productId: string | null): Promise<void> {
    this.patch(key, { productId: productId ?? '', variantId: '', productUnitId: '', batchId: '', rateTyped: false, rate: null });
    if (!productId) return;
    const product = await this.ensureProduct(productId);
    const line = this.lines().find((l) => l.key === key);
    if (!product || line?.productId !== productId) return;
    // Item master "Scan required": the line takes it only from its barcode.
    if (product.scanRequired) {
      this.patch(key, { productId: '' });
      toast.error(`${product.name} is added by scanning its barcode`, { description: 'Use the scan box above the lines.' });
      return;
    }
    const unit = product.units.find((u) => u.isActive && u.isSaleDefault) ?? product.units.find((u) => u.isBase);
    this.patch(key, { productUnitId: unit?.id ?? '', rate: unit ? this.listRate(line, unit.id) : null });
  }

  /** A colour / size: its own price fills the rate (unless typed); a batch of another variant no longer fits. */
  protected pickVariant(line: DraftSaleLine, variantId: string | null): void {
    const next = { ...line, variantId: variantId ?? '' };
    const batch = this.batchesOf(line).find((b) => b.batchId === line.batchId);
    this.patch(line.key, {
      variantId: next.variantId,
      batchId: batch && next.variantId && batch.variantId !== next.variantId ? '' : line.batchId,
      rate: line.rateTyped || !line.productUnitId ? line.rate : this.listRate(next, line.productUnitId),
    });
  }

  /** A scanned or typed code: one more of that product (and colour / size) on its line, else a new line. */
  protected async scanned(hit: ProductLookup): Promise<void> {
    const product = await this.ensureProduct(hit.productId);
    if (!product) return;
    const variantId = hit.isDefault ? '' : hit.variantId;
    const unit = (hit.productUnitId ? product.units.find((u) => u.id === hit.productUnitId) : undefined) ?? product.units.find((u) => u.isActive && u.isSaleDefault) ?? product.units.find((u) => u.isBase);
    const same = this.lines().find((l) => l.productId === hit.productId && l.variantId === variantId && l.productUnitId === unit?.id && !l.batchId);
    if (same) {
      this.patch(same.key, { qty: (same.qty ?? 0) + 1 });
      return;
    }
    const draft = newSaleLine({ productId: hit.productId, variantId, productUnitId: unit?.id ?? '', qty: 1 });
    draft.rate = unit ? this.listRate(draft, unit.id) : null;
    this.lines.update((list) => {
      const last = list[list.length - 1];
      return last && !last.productId ? [...list.slice(0, -1), { ...draft, key: last.key }] : [...list, draft];
    });
    toast.success(scanTitle(hit));
  }

  /** A service takes no stock: no batch to pick. */
  protected isService(line: DraftSaleLine): boolean {
    return this.details().get(line.productId)?.type === 'Service';
  }

  protected hasVariants(line: DraftSaleLine): boolean {
    return hasVariants(this.details().get(line.productId));
  }

  /** Colours / sizes of the line's product, with their stock in the store (from its batches). */
  protected variantOptionsOf(line: DraftSaleLine): EntityOption[] {
    const product = this.details().get(line.productId);
    const stock = new Map<string, number>();
    for (const b of this.batches().get(`${line.productId}|${this.storeId()}`) ?? []) stock.set(b.variantId, round((stock.get(b.variantId) ?? 0) + b.qty, 3));
    const options = variantOptions(product, this.storeId() ? stock : null, product?.baseUnitCode);
    for (const o of options) if (this.storeId() && !stock.has(o.id)) o.hint = `${o.hint} · none in store`;
    const chosen = variantOf(product, line.variantId);
    if (chosen && line.variantId && !options.some((o) => o.id === chosen.id)) options.push({ id: chosen.id, label: chosen.name ?? chosen.sku, hint: chosen.sku });
    return options;
  }

  protected pickUnit(line: DraftSaleLine, unitId: string | null): void {
    const id = unitId ?? '';
    this.patch(line.key, line.rateTyped ? { productUnitId: id } : { productUnitId: id, rate: this.listRate(line, id) });
  }

  protected typeRate(key: number, event: Event): void {
    const rate = this.num(event);
    this.patch(key, { rate, rateTyped: rate !== null });
  }

  /** Back to the price list's rate. */
  protected resetRate(line: DraftSaleLine): void {
    this.patch(line.key, { rate: this.listRate(line, line.productUnitId), rateTyped: false });
  }

  /** The price policy's rate when the customer's policy lists the product (per base unit × the unit's factor), else the price list's. */
  protected listRate(line: Pick<DraftSaleLine, 'productId' | 'variantId'>, unitId: string): number | null {
    const product = this.details().get(line.productId);
    const unit = product?.units.find((u) => u.id === unitId);
    if (!product || !unit) return null;
    const fixed = this.policy()?.rates[line.productId];
    return fixed !== undefined ? round(fixed * unit.factorToBase, 2) : variantPrice(product, unit, variantOf(product, line.variantId), this.priceList());
  }

  /** The line's rate comes from the customer's price policy. */
  protected inPolicy(line: DraftSaleLine): boolean {
    return !!line.productId && this.policy()?.rates[line.productId] !== undefined;
  }

  /** Fixed policy rates: the rate box of a listed item cannot be typed over. */
  protected rateLocked(line: DraftSaleLine): boolean {
    return this.inPolicy(line) && this.policy()?.allowManualRate === false;
  }

  private policySeq = 0;
  private async loadPolicy(party: string, date: string): Promise<void> {
    const seq = ++this.policySeq;
    let found: PricePolicyLookup | null = null;
    if (party && date) {
      try {
        found = await firstValueFrom(this.api.policyLookup(party, date));
      } catch (error) {
        toast.error('Could not read the price policy', { description: problemMessage(error) });
      }
    }
    if (seq !== this.policySeq) return;
    this.policy.set(found?.versionNo ? found : null);
    // Lines not typed over (and every listed line when rates are fixed) take the new rate.
    this.lines.update((all) => all.map((l) => {
      if (!l.productUnitId) return l;
      const rate = this.listRate(l, l.productUnitId);
      if (rate === l.rate) return { ...l, rateTyped: false };
      return l.rateTyped && !this.rateLocked(l) ? l : { ...l, rate, rateTyped: false };
    }));
  }

  protected unitsOf(line: DraftSaleLine): ProductUnit[] {
    return this.details().get(line.productId)?.units.filter((u) => u.isActive || u.id === line.productUnitId) ?? [];
  }

  protected unit(line: DraftSaleLine): ProductUnit | null {
    return this.unitsOf(line).find((u) => u.id === line.productUnitId) ?? null;
  }

  protected baseCode(line: DraftSaleLine): string {
    return this.details().get(line.productId)?.baseUnitCode ?? '';
  }

  protected baseQty(line: DraftSaleLine): number | null {
    const unit = this.unit(line);
    const product = this.details().get(line.productId);
    if (!unit || !product || line.qty === null) return null;
    return round(line.qty * variantFactor(product, unit, variantOf(product, line.variantId)), 3);
  }

  protected batchesOf(line: DraftSaleLine): StockBatchRow[] {
    const rows = this.batches().get(`${line.productId}|${this.storeId()}`) ?? [];
    return line.variantId ? rows.filter((b) => b.variantId === line.variantId) : rows;
  }

  /** The server's preview of line `index`: its FIFO cost and profit, and whether the store is short. */
  protected previewOf(index: number) {
    return this.preview()?.lines.find((l) => l.lineNo === index + 1) ?? null;
  }

  protected lineProblem(line: DraftSaleLine): string | null {
    if (!line.productId) return 'Choose a product.';
    if (!line.variantId && this.hasVariants(line)) return 'Choose the colour or size.';
    if (!line.productUnitId) return 'Choose a unit.';
    if (line.qty === null || line.qty <= 0) return 'Enter the quantity.';
    if (line.rate === null) return 'Enter the rate (this price list has none for the product).';
    const a = lineAmounts(line);
    if (!line.discountIsAmount && (line.discount ?? 0) > 100) return 'The discount cannot be over 100%.';
    if (a.discount > a.gross) return 'The discount is more than the line.';
    return null;
  }

  // ------------------------------------------------------------------ save

  protected async save(post: boolean): Promise<void> {
    if (this.pending()) return;
    this.submitted.set(true);
    this.error.set(null);
    const walkIn = this.walkIn();
    if ((!walkIn && !this.customerId()) || !this.storeId() || !this.date()) {
      return this.error.set(walkIn ? 'Choose the store and enter the date.' : 'Choose the customer and the store, and enter the date.');
    }
    const lines = this.lines();
    const bad = lines.findIndex((l) => this.lineProblem(l) !== null);
    if (bad >= 0) return this.error.set(`Line ${bad + 1}: ${this.lineProblem(lines[bad])}`);
    const s = this.sums();
    if (s.discount > s.subtotal) return this.error.set('The bill discount cannot be more than the lines’ total.');
    if (s.received > s.total) return this.error.set('Received now cannot be more than the invoice total.');
    if ((walkIn || s.received > 0) && !this.receivedId()) return this.error.set('Choose the cash or bank account the money went into.');
    const body = this.body();
    if (!body) return;

    this.pending.set(post ? 'post' : 'draft');
    try {
      const id = this.id();
      let saved: Sale;
      if (id) {
        saved = await firstValueFrom(this.api.update(id, body));
        if (post) saved = await firstValueFrom(this.api.post(id));
      } else {
        saved = await firstValueFrom(this.api.create(body, post));
      }
      toast.success(post ? `${saved.invoiceNo} posted` : 'Draft saved');
      await this.router.navigate(['/app/sales/invoices', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(null);
    }
  }

  protected cancel(): void {
    const id = this.id();
    void this.router.navigate(id ? ['/app/sales/invoices', id] : ['/app/sales/invoices']);
  }

  // ------------------------------------------------------------------ loading

  private async runPreview(body: SaveSale, seq: number): Promise<void> {
    this.previewing.set(true);
    try {
      const result = await firstValueFrom(this.api.preview(body));
      if (seq === this.previewSeq) this.preview.set(result);
    } catch {
      if (seq === this.previewSeq) this.preview.set(null);   // save shows the real reason
    } finally {
      if (seq === this.previewSeq) this.previewing.set(false);
    }
  }

  private reset(): void {
    this.lines.set([newSaleLine()]);
    this.submitted.set(false);
    this.error.set(null);
    void this.loadDefaults();
  }

  private async loadDefaults(): Promise<void> {
    try {
      const settings = await firstValueFrom(this.api.settings());
      if (!this.id()) this.setPriceList(settings.defaultPriceList);
    } catch {
      // the rules are optional here: Retail stays
    }
  }

  private async loadSale(id: string): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    try {
      const s = await firstValueFrom(this.api.invoice(id));
      if (s.status !== 'Draft') {
        this.loadError.set(`${s.invoiceNo} is ${s.status.toLowerCase()}: only drafts can be changed.`);
        return;
      }
      await Promise.all(s.lines.map((l) => this.ensureProduct(l.productId)));
      this.kind.set(s.customerPartyId ? 'credit' : 'walkin');
      this.customerId.set(s.customerPartyId ?? '');
      this.walkInName.set(s.walkInName ?? '');
      this.walkInPhone.set(s.walkInPhone ?? '');
      this.storeId.set(s.storeId);
      this.date.set(s.date);
      this.priceList.set(s.priceList);
      this.dueDate.set(s.dueDate ?? '');
      this.customerRef.set(s.customerRef ?? '');
      this.biltyNo.set(s.biltyNo ?? '');
      this.vehicleNo.set(s.vehicleNo ?? '');
      this.notes.set(s.notes ?? '');
      this.discount.set(s.discount || null);
      this.freight.set(s.freight || null);
      this.receivedAmount.set(s.customerPartyId ? s.receivedAmount || null : null);
      this.receivedId.set(s.receivedAccountId ?? '');
      this.lines.set(s.lines.map((l) => {
        const draft = newSaleLine({
          productId: l.productId, variantId: hasVariants(this.details().get(l.productId)) || !this.isDefault(l.productId, l.variantId) ? l.variantId : '',
          productUnitId: l.productUnitId, qty: l.qty, rate: l.rate,
          discount: l.discountPercent ? l.discountPercent : l.discountAmount || null, discountIsAmount: !l.discountPercent && l.discountAmount > 0,
          batchId: l.batchId ?? '', notes: l.notes ?? '',
        });
        return { ...draft, rateTyped: this.listRate(draft, l.productUnitId) !== l.rate };
      }));
    } catch (error) {
      this.loadError.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  private isDefault(productId: string, variantId: string): boolean {
    return this.details().get(productId)?.variants.find((v) => v.id === variantId)?.isDefault ?? true;
  }

  private async loadCustomers(): Promise<void> {
    try {
      this.customers.set(await firstValueFrom(this.accountsApi.parties('Customer')));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadStores(): Promise<void> {
    try {
      const stores = await firstValueFrom(this.stockApi.stores());
      this.stores.set(stores);
      if (!this.storeId() && !this.id()) {
        const first = stores.find((s) => s.isActive && s.kind === 'Finished') ?? stores.find((s) => s.isActive);
        if (first) this.storeId.set(first.id);
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadCashBank(): Promise<void> {
    try {
      const accounts = (await firstValueFrom(this.accountsApi.cashBank())).accounts;
      this.cashBank.set(accounts);
      if (!this.receivedId()) {
        const cash = accounts.find((a) => a.isActive && !a.isFrozen && a.type === 'Cash');
        if (cash) this.receivedId.set(cash.id);
      }
    } catch {
      this.cashBank.set([]);   // without cash & bank rights: credit sales only
    }
  }

  private async loadProducts(): Promise<void> {
    try {
      this.products.set(await firstValueFrom(this.productsApi.list(false)));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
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

  private async ensureBatches(productId: string, storeId: string): Promise<void> {
    const key = `${productId}|${storeId}`;
    if (!storeId || this.batches().has(key)) return;
    this.batches.update((m) => new Map(m).set(key, []));   // one request per product and store
    try {
      const rows = await firstValueFrom(this.stockApi.batches(productId, storeId, false));
      this.batches.update((m) => new Map(m).set(key, rows.filter((b) => b.qty > 0)));
    } catch {
      this.batches.update((m) => {
        const next = new Map(m);
        next.delete(key);
        return next;
      });
    }
  }

  private async loadNextNo(): Promise<void> {
    const branchId = untracked(this.store)?.branchId ?? null;
    const date = untracked(this.date);
    if (!date) return this.nextNo.set(null);
    try {
      const preview = await firstValueFrom(this.seriesApi.next('SIN', branchId, date));
      this.nextNo.set({ text: preview.text });
    } catch (error) {
      this.nextNo.set({ error: problemMessage(error) });
    }
  }
}
