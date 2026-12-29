import { LowerCasePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideEllipsis, lucideListChecks, lucidePlus } from '@ng-icons/lucide';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { today } from '../../../accounts/util/accounts.util';
import { SeriesApi } from '../../../company/series/data-access/series.api';
import { Product, ProductListItem, ProductsApi, ProductUnit, productTypeLabel } from '../../../products/data-access/products.api';
import { formatQty } from '../../../products/data-access/units.api';
import { BatchBalance, STOCK_DOCUMENT_KINDS, StockApi, StockLineInput, Store } from '../../data-access/stock.api';
import { CodeScan } from '../../../products/components/code-scan/code-scan';
import { VariantGrid, VariantQty } from '../../../products/components/variant-grid/variant-grid';
import { ProductLookup } from '../../../products/data-access/products.api';
import { hasVariants, scanTitle, variantCost, variantFactor, variantOf, variantOptions } from '../../../products/data-access/variants';
import { DraftLine, fifo, FifoResult, newLine, round } from './stock-lines';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

/** Series document types (api: Core/Company/SeriesEntities.cs). */
const SERIES: Record<string, string> = { opening: 'OST', transfer: 'STN', count: 'SCN' };

/** Batches with stock of one product in one store, as last read. */
interface Availability {
  loading: boolean;
  batches: BatchBalance[];
  available: number;
  error?: string;
}

/**
 * /app/stock/documents/new/:kind — opening stock, a stock transfer or a stock count. Posted when saved.
 * Every line shows what the store holds and, for issues, which batches it will take (oldest first) at what cost.
 */
@Component({
  selector: 'app-stock-document-form-page',
  imports: [AppDatePicker, CodeScan, VariantGrid, 
    LowerCasePipe, RouterLink, NgIcon, AnimateIcon, HlmButtonImports, HlmDropdownMenuImports, HlmTableImports, HlmScrollAreaImports, NgScrollbar, HlmFieldImports, HlmInputImports, HlmSpinnerImports, SelectImports,
    EmptyState, EntitySelect, FormErrorAlert, FormSection, MoneyPipe, PageHeader,
  ],
  providers: [provideIcons({ lucideCheck, lucideEllipsis, lucideListChecks, lucidePlus })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './stock-document-form.html',
})
export class StockDocumentFormPage {
  private readonly api = inject(StockApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly seriesApi = inject(SeriesApi);
  private readonly router = inject(Router);

  readonly kindSlug = input.required<string>({ alias: 'kind' });

  protected readonly kind = computed(() => STOCK_DOCUMENT_KINDS.find((k) => k.slug === this.kindSlug()) ?? null);
  protected readonly isOpening = computed(() => this.kindSlug() === 'opening');
  protected readonly isTransfer = computed(() => this.kindSlug() === 'transfer');
  protected readonly isCount = computed(() => this.kindSlug() === 'count');

  protected readonly stores = signal<Store[]>([]);
  protected readonly products = signal<ProductListItem[]>([]);
  /** Full products (their units), by id. */
  protected readonly details = signal<ReadonlyMap<string, Product>>(new Map());
  /** By `${storeId}:${productId}:${variantId}` (variant '' for a product without colours or sizes). */
  protected readonly stock = signal<ReadonlyMap<string, Availability>>(new Map());

  protected readonly date = signal(today());
  protected readonly storeId = signal('');
  protected readonly toStoreId = signal('');
  protected readonly notes = signal('');
  private readonly firstDraft = newLine();
  /** Every line; the draft is the one being typed in the entry bar, the rest show in the table. */
  protected readonly lines = signal<DraftLine[]>([this.firstDraft]);
  protected readonly draftKey = signal(this.firstDraft.key);
  /** The line the entry bar edits: the draft, or a table row taken back for a change. */
  protected readonly editKey = signal(this.firstDraft.key);
  /** Add was pressed: the entry bar shows what is missing. */
  protected readonly entryTried = signal(false);
  protected readonly entry = computed(() => this.lines().find((l) => l.key === this.editKey()) ?? this.lines()[this.lines().length - 1]);
  /** The lines that are posted: all but an untouched draft. */
  protected readonly kept = computed(() => this.lines().filter((l) => l.key !== this.draftKey() || !!l.productId || l.qty !== null));
  protected readonly submitted = signal(false);
  protected readonly pending = signal(false);
  protected readonly loadingSheet = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly nextNo = signal<{ text?: string; error?: string } | null>(null);

  protected readonly activeStores = computed(() => this.stores().filter((s) => s.isActive));
  protected readonly multiBranch = computed(() => new Set(this.stores().map((s) => s.branchId)).size > 1);
  protected readonly store = computed(() => this.stores().find((s) => s.id === this.storeId()) ?? null);
  protected readonly toStore = computed(() => this.stores().find((s) => s.id === this.toStoreId()) ?? null);
  protected readonly toStores = computed(() => this.activeStores().filter((s) => s.id !== this.storeId()));

  /** Products the store's branch uses. */
  protected readonly productOptions = computed<EntityOption[]>(() => {
    const branch = this.store()?.branchId;
    return this.products()
      .filter((p) => p.isActive && p.type !== 'Service' && (!branch || p.branchIds.length === 0 || p.branchIds.includes(branch)))   // a service is never stocked
      .map((p) => ({ id: p.id, label: p.name, hint: `${p.sku} · ${productTypeLabel(p.type)} · ${p.baseUnitCode}` }));
  });

  protected readonly totalValue = computed(() => round(this.kept().reduce((sum, l) => sum + (this.lineValue(l) ?? 0), 0), 2));

  protected readonly fmt = (v: number) => formatQty(round(v, 3));
  protected readonly storeLabel = (s: Store) => (this.multiBranch() ? `${s.name} · ${s.branchName}` : s.name);

  constructor() {
    effect(() => {
      this.kindSlug();
      untracked(() => this.reset());
    });
    effect(() => {
      this.date();
      this.storeId();
      untracked(() => void this.loadNextNo());
    });
    // A new store: what each line's product holds there.
    effect(() => {
      const store = this.storeId();
      untracked(() => {
        if (!store) return;
        for (const l of this.lines()) if (this.stockReady(l)) void this.loadStock(store, l.productId, l.variantId);
      });
    });
    liveRefresh([LiveTopics.stock], () => this.reloadStock());
    liveRefresh([LiveTopics.stores], () => this.loadStores());
    liveRefresh([LiveTopics.products, LiveTopics.units], () => this.loadProducts());
    liveRefresh([LiveTopics.series], () => this.loadNextNo());
    void this.loadStores();
    void this.loadProducts();
  }

  protected chooseStore(id: string | null): void {
    this.storeId.set(id ?? '');
    if (this.toStoreId() === id) this.toStoreId.set('');
  }

  // ------------------------------------------------------------------ lines

  protected patch(key: number, change: Partial<DraftLine>): void {
    this.lines.update((list) => list.map((l) => (l.key === key ? { ...l, ...change } : l)));
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value >= 0 ? value : null;
  }

  /** Add (Enter): the entry bar's line goes into the table; a row taken back for a change is just done. */
  protected addLine(): void {
    const line = this.entry();
    this.entryTried.set(true);
    if (this.lineProblem(line)) return;
    this.entryTried.set(false);
    if (line.key !== this.draftKey()) return this.editKey.set(this.draftKey());
    this.newDraft();
    setTimeout(() => document.getElementById('line-product-' + this.draftKey())?.focus());
  }

  /** A table row back into the entry bar; Update puts it back. */
  protected editLine(key: number): void {
    this.entryTried.set(false);
    this.editKey.set(key);
  }

  protected remove(key: number): void {
    if (key === this.draftKey()) return;
    this.lines.update((list) => list.filter((l) => l.key !== key));
    if (this.editKey() === key) this.editKey.set(this.draftKey());
  }

  /** A fresh, empty draft at the end for the entry bar. */
  private newDraft(): void {
    const draft = newLine();
    this.lines.update((list) => [...list, draft]);
    this.draftKey.set(draft.key);
    this.editKey.set(draft.key);
  }

  /** The table's lines (all but the draft), in order, with their number on the document. */
  protected readonly rows = computed(() => this.lines().filter((l) => l.key !== this.draftKey()));

  protected async pickProduct(key: number, productId: string | null): Promise<void> {
    this.patch(key, { productId: productId ?? '', variantId: '', productUnitId: '', batchId: '' });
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
    this.patch(key, { productUnitId: product.units.find((u) => u.isBase)?.id ?? '' });
    if (this.storeId() && !hasVariants(product)) await this.loadStock(this.storeId(), productId, '');
  }

  protected hasVariants(line: DraftLine): boolean {
    return hasVariants(this.details().get(line.productId));
  }

  /** Stock can be read once the line says which variant (a product with colours or sizes needs one). */
  private stockReady(line: DraftLine): boolean {
    return !!line.productId && (!!line.variantId || !this.hasVariants(line));
  }

  protected variantOptionsOf(line: DraftLine): EntityOption[] {
    const product = this.details().get(line.productId);
    const options = variantOptions(product);
    const chosen = variantOf(product, line.variantId);
    if (chosen && line.variantId && !options.some((o) => o.id === chosen.id)) {
      options.push({ id: chosen.id, label: chosen.name ?? 'No colour / size (old stock)', hint: chosen.sku });
    }
    return options;
  }

  protected async pickVariant(line: DraftLine, variantId: string | null): Promise<void> {
    const id = variantId ?? '';
    const product = this.details().get(line.productId);
    const unit = this.unit(line);
    const cost = this.isOpening() && product && unit ? variantCost(product, unit, variantOf(product, id)) : null;
    this.patch(line.key, { variantId: id, batchId: '', ...(line.rate === null && cost !== null ? { rate: cost } : {}) });
    if (id && this.storeId()) await this.loadStock(this.storeId(), line.productId, id);
  }

  /** A scanned or typed code: one more of it on its line, else a new line. */
  protected async scanned(hit: ProductLookup): Promise<void> {
    const product = await this.ensureProduct(hit.productId);
    if (!product) return;
    const variantId = hit.isDefault ? '' : hit.variantId;
    const unit = (hit.productUnitId ? product.units.find((u) => u.id === hit.productUnitId) : undefined) ?? product.units.find((u) => u.isBase);
    const same = this.lines().find((l) => l.key !== this.draftKey() && l.productId === hit.productId && l.variantId === variantId && l.productUnitId === unit?.id && !l.batchId);
    if (same) return this.patch(same.key, { qty: (same.qty ?? 0) + 1 });
    const rate = this.isOpening() && unit ? variantCost(product, unit, variantOf(product, variantId)) : null;
    this.place([newLine({ productId: hit.productId, variantId, productUnitId: unit?.id ?? '', qty: 1, rate })]);
    if (this.storeId()) void this.loadStock(this.storeId(), hit.productId, variantId);
    toast.success(scanTitle(hit));
  }

  /** The line whose colour × size grid is open. */
  protected readonly gridKey = signal<number | null>(null);
  protected readonly gridLine = computed(() => this.lines().find((l) => l.key === this.gridKey()) ?? null);

  /** One line per colour / size typed in the grid, in place of the line it was opened from. */
  protected gridAdded(rows: VariantQty[]): void {
    const line = this.gridLine();
    this.gridKey.set(null);
    const product = line ? this.details().get(line.productId) : undefined;
    if (!line || !product) return;
    const unit = this.unit(line);
    const { key, ...rest } = line;
    const lines = rows.map((r, i) => {
      const cost = this.isOpening() && unit ? variantCost(product, unit, variantOf(product, r.variantId)) : null;
      const next = newLine({ ...rest, variantId: r.variantId, qty: r.qty, batchId: '', rate: line.rate ?? cost });
      return i === 0 ? { ...next, key } : next;
    });
    this.lines.update((list) => list.flatMap((l) => (l.key === line.key ? lines : [l])));
    // Opened from the entry bar: its rows go to the table, and a fresh draft takes the bar.
    if (line.key === this.draftKey()) this.newDraft();
    if (this.storeId()) for (const r of rows) void this.loadStock(this.storeId(), line.productId, r.variantId);
  }

  /** New lines go into the table, before the draft in the entry bar. */
  private place(lines: DraftLine[]): void {
    this.lines.update((list) => {
      const at = list.findIndex((l) => l.key === this.draftKey());
      return at < 0 ? [...list, ...lines] : [...list.slice(0, at), ...lines, ...list.slice(at)];
    });
  }

  protected productName(line: DraftLine): string {
    return this.details().get(line.productId)?.name ?? this.products().find((p) => p.id === line.productId)?.name ?? '—';
  }

  protected variantName(line: DraftLine): string | null {
    return line.variantId ? (variantOf(this.details().get(line.productId), line.variantId)?.name ?? null) : null;
  }

  protected batchName(line: DraftLine): string | null {
    return line.batchId ? (this.batchOptions(line).find((b) => b.batchId === line.batchId)?.batchNo ?? null) : null;
  }

  protected unitsOf(line: DraftLine): ProductUnit[] {
    return this.details().get(line.productId)?.units.filter((u) => u.isActive || u.id === line.productUnitId) ?? [];
  }

  protected unit(line: DraftLine): ProductUnit | null {
    return this.unitsOf(line).find((u) => u.id === line.productUnitId) ?? null;
  }

  protected baseCode(line: DraftLine): string {
    return this.details().get(line.productId)?.baseUnitCode ?? '';
  }

  protected baseQty(line: DraftLine): number | null {
    const unit = this.unit(line);
    return unit && line.qty !== null ? round(line.qty * this.factor(line, unit), 3) : null;
  }

  private factor(line: DraftLine, unit: ProductUnit): number {
    const product = this.details().get(line.productId);
    return product ? variantFactor(product, unit, variantOf(product, line.variantId)) : unit.factorToBase;
  }

  protected availability(line: DraftLine): Availability | null {
    return this.stockReady(line) && this.storeId() ? (this.stock().get(`${this.storeId()}:${line.productId}:${line.variantId}`) ?? null) : null;
  }

  /** Counts: counted − book, in base units. */
  protected difference(line: DraftLine): number | null {
    const a = this.availability(line);
    const counted = this.baseQty(line);
    return a && !a.loading && counted !== null ? round(counted - a.available, 3) : null;
  }

  /** Transfers and count losses: the batches the issue will take. */
  protected issue(line: DraftLine): FifoResult | null {
    const a = this.availability(line);
    if (!a || a.loading || this.isOpening()) return null;   // opening only brings stock in
    const qty = this.isTransfer() ? this.baseQty(line) : -(this.difference(line) ?? 0);
    return qty && qty > 0 ? fifo(a.batches, qty, line.batchId) : null;
  }

  /** Signed value of the line; null when not known yet (a count gain without a rate takes the latest cost on the server). */
  protected lineValue(line: DraftLine): number | null {
    if (this.isOpening()) return line.qty !== null && line.rate !== null ? round(line.qty * line.rate, 2) : null;
    if (this.isTransfer()) return this.issue(line)?.value ?? null;
    const diff = this.difference(line);
    if (diff === null || diff === 0) return diff === 0 ? 0 : null;
    if (diff < 0) return -(this.issue(line)?.value ?? 0);
    const unit = this.unit(line);
    return line.rate !== null && unit ? round((diff / this.factor(line, unit)) * line.rate, 2) : null;
  }

  protected batchOptions(line: DraftLine): BatchBalance[] {
    return this.availability(line)?.batches ?? [];
  }

  /** Counts: every product the store holds, at its book quantity (change the ones that differ). */
  protected async loadCountSheet(): Promise<void> {
    const store = this.storeId();
    if (!store) return;
    this.loadingSheet.set(true);
    try {
      const rows = await firstValueFrom(this.api.countSheet(store));
      await Promise.all(rows.map((r) => this.ensureProduct(r.productId)));
      // A product with colours or sizes is counted per variant: one line each.
      const sheet = rows.flatMap((r) => r.variants.length
        ? r.variants.map((v) => ({ productId: r.productId, variantId: hasVariants(this.details().get(r.productId)) || !v.isDefault ? v.variantId : '', qty: v.qty }))
        : [{ productId: r.productId, variantId: '', qty: r.qty }]);
      await Promise.all(sheet.map((r) => this.loadStock(store, r.productId, r.variantId)));
      const have = new Set(this.lines().filter((l) => l.productId).map((l) => `${l.productId}:${l.variantId}`));
      const added = sheet.filter((r) => !have.has(`${r.productId}:${r.variantId}`)).map((r) =>
        newLine({ productId: r.productId, variantId: r.variantId, productUnitId: this.details().get(r.productId)?.units.find((u) => u.isBase)?.id ?? '', qty: r.qty }));
      this.place(added);
      toast.success(added.length ? `${added.length} products added at their book quantity` : 'Every product in this store is already listed');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loadingSheet.set(false);
    }
  }

  // ------------------------------------------------------------------ save

  protected lineProblem(line: DraftLine): string | null {
    if (!line.productId) return 'Choose a product.';
    if (!line.variantId && this.hasVariants(line)) return 'Choose the colour or size.';
    if (!line.productUnitId) return 'Choose a unit.';
    if (line.qty === null || (!this.isCount() && line.qty <= 0)) return this.isCount() ? 'Enter the counted quantity.' : 'Enter the quantity.';
    if (this.isOpening() && line.rate === null) return 'Enter the cost.';
    const issue = this.issue(line);
    if (issue && issue.short > 0) return `Only ${this.fmt((this.availability(line)?.available ?? 0))} ${this.baseCode(line)} in this store.`;
    return null;
  }

  protected async save(): Promise<void> {
    const k = this.kind();
    if (!k || this.pending()) return;
    this.submitted.set(true);
    this.error.set(null);
    if (!this.storeId() || !this.date() || (this.isTransfer() && !this.toStoreId())) return this.error.set('Fill in the date and the store.');
    const lines = this.kept();
    if (!lines.length) return this.error.set('Add at least one line: choose a product, or scan a code.');
    const bad = lines.findIndex((l) => this.lineProblem(l) !== null);
    if (bad >= 0) return this.error.set(`Line ${bad + 1}: ${this.lineProblem(lines[bad])}`);

    const body: StockLineInput[] = lines.map((l) => ({
      productId: l.productId, variantId: l.variantId || null, productUnitId: l.productUnitId, qty: l.qty!, rate: l.rate, batchId: l.batchId || null,
      batchNo: l.batchNo.trim() || null, notes: l.notes.trim() || null,
    }));
    const common = { date: this.date(), notes: this.notes().trim() || null, lines: body };
    this.pending.set(true);
    try {
      const saved = await firstValueFrom(
        this.isTransfer()
          ? this.api.postTransfer({ ...common, fromStoreId: this.storeId(), toStoreId: this.toStoreId() })
          : this.isCount()
            ? this.api.postCount({ ...common, storeId: this.storeId() })
            : this.api.postOpening({ ...common, storeId: this.storeId() }),
      );
      toast.success(`${saved.docNo} posted`);
      await this.router.navigate(['/app/stock/documents', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected cancel(): void {
    void this.router.navigate(['/app/stock/documents']);
  }

  // ------------------------------------------------------------------ loading

  private reset(): void {
    const draft = newLine();
    this.lines.set([draft]);
    this.draftKey.set(draft.key);
    this.editKey.set(draft.key);
    this.entryTried.set(false);
    this.submitted.set(false);
    this.error.set(null);
    this.toStoreId.set('');
    void this.loadNextNo();
  }

  private async loadStores(): Promise<void> {
    try {
      const stores = await firstValueFrom(this.api.stores());
      this.stores.set(stores);
      if (!this.storeId()) {
        const prefer = this.isCount() || this.isTransfer() ? undefined : stores.find((s) => s.isActive && s.kind === 'Raw');
        const first = prefer ?? stores.find((s) => s.isActive);
        if (first) this.storeId.set(first.id);
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadProducts(): Promise<void> {
    try {
      this.products.set(await firstValueFrom(this.productsApi.list(false)));
      if (this.details().size) {
        const ids = [...this.details().keys()];
        this.details.set(new Map());
        await Promise.all(ids.map((id) => this.ensureProduct(id)));
      }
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

  private async loadStock(storeId: string, productId: string, variantId: string): Promise<void> {
    const key = `${storeId}:${productId}:${variantId}`;
    const before = this.stock().get(key);
    this.stock.update((m) => new Map(m).set(key, { loading: !before, batches: before?.batches ?? [], available: before?.available ?? 0 }));
    try {
      const preview = await firstValueFrom(this.api.pick(storeId, productId, variantId || null, null, null));
      this.stock.update((m) => new Map(m).set(key, { loading: false, batches: preview.batches, available: preview.available }));
    } catch (error) {
      this.stock.update((m) => new Map(m).set(key, { loading: false, batches: [], available: 0, error: problemMessage(error) }));
    }
  }

  private async reloadStock(): Promise<void> {
    await Promise.all([...this.stock().keys()].map((key) => {
      const [store, product, variant] = key.split(':');
      return this.loadStock(store, product, variant ?? '');
    }));
  }

  private async loadNextNo(): Promise<void> {
    const type = SERIES[untracked(this.kindSlug)];
    const branchId = untracked(this.store)?.branchId ?? null;
    const date = untracked(this.date);
    if (!type || !date) return this.nextNo.set(null);
    try {
      const preview = await firstValueFrom(this.seriesApi.next(type, branchId, date));
      this.nextNo.set({ text: preview.text });
    } catch (error) {
      this.nextNo.set({ error: problemMessage(error) });
    }
  }
}
