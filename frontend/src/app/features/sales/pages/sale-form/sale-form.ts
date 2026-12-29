import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideChevronDown, lucideChevronUp, lucideEllipsis, lucidePlus, lucideTriangleAlert } from '@ng-icons/lucide';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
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
import {
  PRICE_LISTS, PriceList, PricePolicyLookup, ReturnableSaleLine, Sale, SALE_KINDS, SaleKind, SalePreview, SalesApi, SaveSale,
} from '../../data-access/sales.api';
import { CodeScan } from '../../../products/components/code-scan/code-scan';
import { ProductLookup } from '../../../products/data-access/products.api';
import { hasVariants, scanTitle, variantFactor, variantOf, variantOptions, variantPrice } from '../../../products/data-access/variants';
import { DraftSaleLine, isBlankLine, lineAmounts, newSaleLine, round } from './sale-lines';
import { CarryBillDialog, CarryChoice } from '../../components/carry-bill-dialog/carry-bill-dialog';
import { CarriedBill, SaleCarry } from '../../data-access/sale-carry';
import { ShortcutKey, useShortcuts } from '../../../../core/shortcuts/shortcuts';

type SaleTo = 'credit' | 'walkin';

/**
 * /app/sales/returns/new (?from=<invoice>) and /:id/edit — a sales return: every line takes goods back, from a posted invoice line
 * (its rate, discount and tax; never more than is left) or, when Sales rules allow it, without an invoice.
 * /app/sales/invoices/new and /:id/edit — a sale invoice; a line may also be a return (eas-accounts' R line, Alt+R) for an exchange.
 *
 * A sale invoice (eas-accounts' sale screen, without the fabric parts): a customer
 * on credit or a walk-in paying cash; a price list that fills each line's rate; lines out of a store, FIFO or from a chosen
 * batch; freight and a bill discount; money received now. While typing, the server works out each line's cost and profit
 * and warns about short stock, the credit limit and selling below cost. Save as a draft, or save and post.
 */
@Component({
  selector: 'app-sale-form-page',
  imports: [
    RouterLink, NgIcon, AnimateIcon, HlmAlertImports, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports,
    HlmToggleGroupImports, HlmDropdownMenuImports, HlmTableImports, NgScrollbar, SelectImports, AppDatePicker, CodeScan, EmptyState, EntitySelect, FormErrorAlert, FormSection, ShortcutKey, MoneyPipe, PageHeader, CarryBillDialog,
  ],
  providers: [provideIcons({ lucideCheck, lucideChevronDown, lucideChevronUp, lucideEllipsis, lucidePlus, lucideTriangleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sale-form.html',
})
export class SaleFormPage {
  private readonly api = inject(SalesApi);
  private readonly carry = inject(SaleCarry);
  private readonly stockApi = inject(StockApi);
  private readonly accountsApi = inject(AccountsApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly seriesApi = inject(SeriesApi);
  private readonly router = inject(Router);

  /** Set on /:id/edit. */
  readonly id = input<string | null>(null);
  /** From the route: an invoice or a sales return. */
  readonly saleKind = input<SaleKind>('Invoice');
  /** ?from=<posted invoice>: a return starts with that invoice's lines that can still come back. */
  readonly from = input<string | null>(null);
  protected readonly k = computed(() => SALE_KINDS[this.saleKind()]);
  protected readonly isReturnDoc = computed(() => this.saleKind() === 'Return');
  /** New lines and scanned goods: sold, or coming back (Alt+S / Alt+R). A return is all coming back. */
  protected readonly entryMode = signal<'sale' | 'return'>('sale');
  /** The customer's (or walk-in) posted invoice lines that can still come back. */
  protected readonly returnable = signal<ReturnableSaleLine[]>([]);
  protected readonly allowNoInvoice = signal(true);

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
  protected readonly kind = signal<SaleTo>('credit');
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
  private readonly firstDraft = newSaleLine();
  /** Every line; the last is the one being typed in the entry bar (the draft), the rest show in the table. */
  protected readonly lines = signal<DraftSaleLine[]>([this.firstDraft]);
  protected readonly draftKey = signal(this.firstDraft.key);
  /** The line the entry bar edits: the draft, or a table row taken back for a change. */
  protected readonly editKey = signal(this.firstDraft.key);
  /** Add was pressed: the entry bar shows what is missing. */
  protected readonly entryTried = signal(false);
  protected readonly entry = computed(() => this.lines().find((l) => l.key === this.editKey()) ?? this.lines()[this.lines().length - 1]);
  /** The lines that go to the server: all but an untouched draft. */
  protected readonly kept = computed(() => this.lines().filter((l) => l.key !== this.draftKey() || !isBlankLine(l)));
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
  /** The ask before going to the POS screen with lines entered. */
  protected readonly carryOpen = signal(false);
  /** Lines the POS screen can hold: a product, a quantity and a rate. */
  private readonly carriable = computed(() => this.kept().filter((l) => l.productId && l.productUnitId && l.qty && l.rate !== null));
  protected readonly carryCount = computed(() => this.carriable().length);
  /** What the POS bill has no place for. */
  protected readonly carryLeftBehind = computed(() =>
    this.kept().some((l) => l.discount || l.batchId || l.notes.trim()) || this.discount() || this.freight() || this.notes().trim()
      ? 'Discounts, freight, batches and notes stay behind.' : '');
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

  /**
   * The invoice's sums, like the server works them out (SaleService.FillAsync); lines coming back count against it. The server's
   * preview wins when there is one: it knows the tax, and a line back from an invoice its share of that invoice's discounts.
   */
  protected readonly sums = computed(() => {
    const rows = this.lines().map((l) => lineAmounts(l));
    const p = this.preview();
    const sold = round(rows.reduce((s, r, i) => s + (this.lines()[i].isReturn ? 0 : r.amount), 0), 2);
    const back = round(rows.reduce((s, r, i) => s + (this.lines()[i].isReturn ? r.amount : 0), 0), 2);
    const subtotal = p?.subtotal ?? round(sold - back, 2);
    const discount = this.discount() ?? 0;
    const freight = this.freight() ?? 0;
    const tax = p?.taxTotal ?? 0;   // the server knows the rate of the date and each product's own
    const total = p?.total ?? round(subtotal - discount + freight + tax, 2);
    const credit = total < 0;
    const typed = this.receivedAmount() ?? 0;
    const received = this.walkIn() ? total : credit ? -typed : typed;
    const before = this.walkIn() ? null : (this.customer()?.balance ?? null);
    return {
      rows, sold, back, subtotal, discount, freight, tax, total, credit, received, before,
      after: before === null ? null : round(before + total - received, 2),
    };
  });
  /** Lines coming back, for the totals panel. */
  protected readonly returnLines = computed(() => this.kept().filter((l) => l.isReturn).length);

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
    const lines = this.kept();
    if (lines.length === 0) return null;
    if (lines.some((l) => this.lineProblem(l) !== null)) return null;
    // Not from sums(): they wait on the preview, which waits on this body. A walk-in pays the server's total.
    // Paid back on a credit is typed as a plain number; the sign comes from the lines (more back than sold = a credit).
    const net = lines.reduce((s, l) => s + (l.isReturn ? -1 : 1) * lineAmounts(l).amount, 0) - (this.discount() ?? 0) + (this.freight() ?? 0);
    const typed = this.receivedAmount() ?? 0;
    const received = walkIn ? 0 : net < 0 ? -typed : typed;
    return {
      kind: this.saleKind(),
      customerPartyId: walkIn ? null : this.customerId(),
      walkInName: walkIn ? this.walkInName().trim() || null : null,
      walkInPhone: walkIn ? this.walkInPhone().trim() || null : null,
      storeId: this.storeId(), date: this.date(), priceList: this.priceList(),
      dueDate: walkIn ? null : this.dueDate() || null,
      customerRef: this.customerRef().trim() || null, biltyNo: this.biltyNo().trim() || null, vehicleNo: this.vehicleNo().trim() || null,
      notes: this.notes().trim() || null, discount: this.discount() ?? 0, freight: this.freight() ?? 0,
      receivedAmount: received, receivedAccountId: walkIn || received !== 0 ? this.receivedId() || null : null,
      lines: lines.map((l) => (l.src
        ? {
          productId: l.src.productId, variantId: l.src.variantId, productUnitId: l.src.productUnitId, qty: l.qty!, rate: l.src.rate,
          isReturn: true, returnOfLineId: l.src.lineId, notes: l.notes.trim() || null,
        }
        : {
          productId: l.productId, variantId: l.variantId || null, productUnitId: l.productUnitId, qty: l.qty!, rate: l.rate!,
          discountPercent: l.discountIsAmount ? null : l.discount, discountAmount: l.discountIsAmount ? (l.discount ?? 0) : null,
          batchId: l.isReturn ? null : l.batchId || null, notes: l.notes.trim() || null, isReturn: l.isReturn, returnOfLineId: null,
        })),
    };
  });

  private previewTimer: ReturnType<typeof setTimeout> | undefined;
  private previewSeq = 0;

  constructor() {
    // Alt+S sells, Alt+R takes back (eas-accounts' keys): new and scanned lines follow; an empty last line switches too.
    const mode = (m: 'sale' | 'return') => () => (this.isReturnDoc() ? false : this.setEntryMode(m));
    useShortcuts([
      { keys: 'enter', label: 'Add the line (in Qty, Rate, Discount or Note)' },
      { keys: 'alt+s', label: 'New lines are sales', run: mode('sale') }, { keys: 'alt+r', label: 'New lines are returns', run: mode('return') },
    ]);
    effect(() => {
      const id = this.id();
      const ret = this.isReturnDoc();
      untracked(() => {
        this.entryMode.set(ret ? 'return' : 'sale');
        if (id) void this.loadSale(id);
        else this.reset();
      });
    });
    // The customer's posted invoice lines that can still come back (walk-in: walk-in invoices).
    effect(() => {
      const party = this.walkIn() ? null : this.customerId() || undefined;
      const except = this.id();
      untracked(() => void this.loadReturnable(party, except));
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
      this.previewTimer = setTimeout(() => void this.runPreview(body, seq, untracked(this.id)), 400);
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

  /** Add (Enter): the entry bar's line goes into the table; a row taken back for a change is just done. */
  protected addLine(): void {
    const line = this.entry();
    this.entryTried.set(true);
    if (this.lineProblem(line)) return;
    this.entryTried.set(false);
    if (line.key !== this.draftKey()) {
      this.editKey.set(this.draftKey());
      return;
    }
    const next = newSaleLine({ isReturn: this.isReturnDoc() || this.entryMode() === 'return' });
    this.lines.update((list) => [...list, next]);
    this.draftKey.set(next.key);
    this.editKey.set(next.key);
    setTimeout(() => document.getElementById('line-product-' + next.key)?.focus());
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

  /** Loaded lines, then a fresh draft for the entry bar. */
  private setLines(rows: DraftSaleLine[]): void {
    const draft = newSaleLine({ isReturn: this.isReturnDoc() || this.entryMode() === 'return' });
    this.lines.set([...rows, draft]);
    this.draftKey.set(draft.key);
    this.editKey.set(draft.key);
    this.entryTried.set(false);
  }

  protected productName(line: DraftSaleLine): string {
    return line.src?.productName ?? this.products().find((p) => p.id === line.productId)?.name ?? '—';
  }

  protected variantName(line: DraftSaleLine): string | null {
    if (line.src) return line.src.variantName;
    const v = line.variantId ? variantOf(this.details().get(line.productId), line.variantId) : null;
    return v ? v.name ?? v.sku : null;
  }

  protected batchName(line: DraftSaleLine): string | null {
    return line.batchId ? this.batchesOf(line).find((b) => b.batchId === line.batchId)?.batchNo ?? null : null;
  }

  // ------------------------------------------------------------------ goods back

  protected setEntryMode(value: unknown): void {
    if (value !== 'sale' && value !== 'return') return;
    this.entryMode.set(value);
    const draft = this.lines().find((l) => l.key === this.draftKey());
    if (draft && !draft.src) this.setLineType(draft, value === 'return');
  }

  /** Sold or coming back. A line back from an invoice loses its invoice when it becomes a sale. */
  protected setLineType(line: DraftSaleLine, isReturn: boolean): void {
    if (line.isReturn === isReturn) return;
    this.patch(line.key, isReturn ? { isReturn, batchId: '' } : { isReturn, src: null, rateTyped: false, rate: line.productUnitId ? this.listRate(line, line.productUnitId) : line.rate });
  }

  /** What is still left to come back on an invoice line, in its own unit, less what other lines of this form already take. */
  protected leftOf(src: ReturnableSaleLine, exceptKey: number | null = null): number {
    const here = this.lines().filter((l) => l.src?.lineId === src.lineId && l.key !== exceptKey).reduce((s, l) => s + (l.qty ?? 0), 0);
    return round((src.baseQty - src.returned) / src.factor - here, 3);
  }

  protected sourceLabel(r: ReturnableSaleLine): string {
    return `${r.invoiceNo} · ${r.productName}${r.variantName ? ' · ' + r.variantName : ''}`;
  }

  /** The invoice lines a return line can name: those with something left (and its own), and "without invoice" when allowed. */
  protected sourceOptions(line: DraftSaleLine): EntityOption[] {
    const options: EntityOption[] = this.returnable()
      .filter((r) => r.lineId === line.src?.lineId || this.leftOf(r) > 0)
      .map((r) => ({
        id: r.lineId, label: this.sourceLabel(r),
        hint: `${new Date(`${r.date}T00:00:00`).toLocaleDateString('en-GB', { day: '2-digit', month: 'short' })} · ${this.fmt(this.leftOf(r, line.key))} ${r.unitCode} left @ ${r.rate}`,
      }));
    if (this.allowNoInvoice()) options.unshift({ id: 'none', label: 'Without invoice', hint: 'Into its latest batch, at that batch cost' });
    return options;
  }

  protected async pickSource(line: DraftSaleLine, id: string | null): Promise<void> {
    if (!id || id === 'none') {
      this.patch(line.key, { src: null, productId: id ? line.productId : '', rateTyped: false });
      return;
    }
    const src = this.returnable().find((r) => r.lineId === id);
    if (!src) return;
    await this.ensureProduct(src.productId);
    const left = this.leftOf(src, line.key);
    this.patch(line.key, {
      src, productId: src.productId, variantId: this.isDefault(src.productId, src.variantId) ? '' : src.variantId, productUnitId: src.productUnitId,
      rate: src.rate, rateTyped: true, discount: null, batchId: '', qty: line.qty && line.qty <= left ? line.qty : left,
    });
  }

  private returnableSeq = 0;
  private async loadReturnable(party: string | null | undefined, exceptId: string | null): Promise<void> {
    const seq = ++this.returnableSeq;
    if (party === undefined) return this.returnable.set([]);   // a customer sale with no customer chosen yet
    try {
      const rows = await firstValueFrom(this.api.returnable(party, exceptId));
      if (seq === this.returnableSeq) this.returnable.set(rows);
    } catch (error) {
      if (seq === this.returnableSeq) this.returnable.set([]);
      toast.error('Could not read the invoices goods can come back on', { description: problemMessage(error) });
    }
  }

  /** ?from=<invoice>: its customer and store, and one line for each of its lines with something left to come back. */
  private async startFrom(saleId: string): Promise<void> {
    try {
      const s = await firstValueFrom(this.api.invoice(saleId));
      this.kind.set(s.customerPartyId ? 'credit' : 'walkin');
      this.customerId.set(s.customerPartyId ?? '');
      this.walkInName.set(s.walkInName ?? '');
      this.walkInPhone.set(s.walkInPhone ?? '');
      this.storeId.set(s.storeId);
      this.customerRef.set(s.invoiceNo ?? '');
      const rows = (await firstValueFrom(this.api.returnable(s.customerPartyId, null))).filter((r) => r.saleId === saleId);
      this.returnable.set(rows);
      await Promise.all(rows.map((r) => this.ensureProduct(r.productId)));
      if (rows.length === 0) {
        toast.info(`Nothing of ${s.invoiceNo} is left to come back`);
        return;
      }
      this.setLines(rows.map((r) => newSaleLine({
        isReturn: true, src: r, productId: r.productId, variantId: this.isDefault(r.productId, r.variantId) ? '' : r.variantId, productUnitId: r.productUnitId,
        rate: r.rate, rateTyped: true, qty: round((r.baseQty - r.returned) / r.factor, 3),
      })));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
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
    const back = this.entryMode() === 'return';
    // Coming back: the newest invoice line of this product (and colour / size) with something left, else without invoice.
    const src = back ? this.returnable().find((r) => r.productId === hit.productId && (!variantId || r.variantId === variantId) && this.leftOf(r) >= 1) ?? null : null;
    const same = this.lines().find((l) => l.key !== this.draftKey() && l.isReturn === back && l.productId === hit.productId && l.variantId === variantId && !l.batchId
      && (src ? l.src?.lineId === src.lineId : !l.src && l.productUnitId === unit?.id));
    if (same && (!src || this.leftOf(src) >= 1)) {
      this.patch(same.key, { qty: (same.qty ?? 0) + 1 });
      return;
    }
    const draft = src
      ? newSaleLine({ isReturn: true, src, productId: src.productId, variantId, productUnitId: src.productUnitId, qty: 1, rate: src.rate, rateTyped: true })
      : newSaleLine({ isReturn: back, productId: hit.productId, variantId, productUnitId: unit?.id ?? '', qty: 1 });
    if (!src) draft.rate = unit ? this.listRate(draft, unit.id) : null;
    // Straight into the table, before the line being typed.
    this.lines.update((list) => {
      const at = list.findIndex((l) => l.key === this.draftKey());
      return [...list.slice(0, at), draft, ...list.slice(at)];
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
    if (line.src) {
      if (line.qty === null || line.qty <= 0) return 'Enter how many came back.';
      const left = this.leftOf(line.src, line.key);
      return line.qty > left ? `Only ${this.fmt(left)} ${line.src.unitCode} of ${line.src.invoiceNo} is left to come back.` : null;
    }
    if (line.isReturn && !this.allowNoInvoice()) return 'Choose the invoice it was sold on.';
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
    const lines = this.kept();
    if (lines.length === 0) return this.error.set('Add at least one line: choose a product, or scan a code.');
    const bad = lines.findIndex((l) => this.lineProblem(l) !== null);
    if (bad >= 0) return this.error.set(`Line ${bad + 1}: ${this.lineProblem(lines[bad])}`);
    const s = this.sums();
    if (s.discount > s.sold) return this.error.set('The bill discount cannot be more than the total of the lines sold.');
    if (!walkIn && Math.abs(s.received) > Math.abs(s.total)) {
      return this.error.set(s.credit ? 'Paid back now cannot be more than the credit.' : 'Received now cannot be more than the invoice total.');
    }
    if ((walkIn || s.received !== 0) && !this.receivedId()) return this.error.set('Choose the cash or bank account the money went into or came out of.');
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
      await this.router.navigate([this.k().base, saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(null);
    }
  }

  protected toPos(): void {
    if (this.carryCount()) this.carryOpen.set(true);
    else void this.router.navigateByUrl('/app/sales/pos');
  }

  protected carryTo(choice: CarryChoice): void {
    this.carryOpen.set(false);
    if (choice === 'take') {
      this.carry.put({
        customerPartyId: this.walkIn() ? null : this.customerId() || null, storeId: this.storeId(), priceList: this.priceList(),
        lines: this.carriable().map((l) => ({ productId: l.productId, variantId: l.variantId, productUnitId: l.productUnitId, qty: l.qty!, rate: l.rate!, isReturn: l.isReturn, src: l.src })),
      });
    }
    void this.router.navigateByUrl('/app/sales/pos');
  }

  /** A bill brought from the POS screen. */
  private async applyCarry(bill: CarriedBill): Promise<void> {
    await Promise.all(bill.lines.map((l) => this.ensureProduct(l.productId)));
    this.kind.set(bill.customerPartyId ? 'credit' : 'walkin');
    this.customerId.set(bill.customerPartyId ?? '');
    if (bill.storeId) this.storeId.set(bill.storeId);
    this.priceList.set(bill.priceList);
    this.setLines(bill.lines.map((l) => {
      const draft = newSaleLine({ productId: l.productId, variantId: l.variantId, productUnitId: l.productUnitId, qty: l.qty, rate: l.rate, isReturn: l.isReturn, src: l.src });
      return { ...draft, rateTyped: !!draft.src || this.listRate(draft, l.productUnitId) !== l.rate };
    }));
    toast.success(`Bill brought over: ${bill.lines.length} ${bill.lines.length === 1 ? 'line' : 'lines'}`);
  }

  protected cancel(): void {
    const id = this.id();
    void this.router.navigate(id ? [this.k().base, id] : [this.k().base]);
  }

  // ------------------------------------------------------------------ loading

  private async runPreview(body: SaveSale, seq: number, id: string | null): Promise<void> {
    this.previewing.set(true);
    try {
      const result = await firstValueFrom(this.api.preview(body, id));
      if (seq === this.previewSeq) this.preview.set(result);
    } catch {
      if (seq === this.previewSeq) this.preview.set(null);   // save shows the real reason
    } finally {
      if (seq === this.previewSeq) this.previewing.set(false);
    }
  }

  private reset(): void {
    this.setLines([]);
    this.submitted.set(false);
    this.error.set(null);
    const carried = this.isReturnDoc() ? null : this.carry.take();
    void this.loadDefaults().then(() => carried && this.applyCarry(carried));
    const from = this.from();
    if (from && this.isReturnDoc()) void this.startFrom(from);
  }

  private async loadDefaults(): Promise<void> {
    try {
      const settings = await firstValueFrom(this.api.settings());
      this.allowNoInvoice.set(settings.returnWithoutInvoice);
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
      void this.loadDefaults();
      // Its own return lines name invoice lines: read them, its own quantities not counted against what is left.
      const sources = s.lines.some((l) => l.returnOfLineId) ? await firstValueFrom(this.api.returnable(s.customerPartyId, id)) : [];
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
      this.setLines(s.lines.map((l) => {
        const draft = newSaleLine({
          productId: l.productId, variantId: hasVariants(this.details().get(l.productId)) || !this.isDefault(l.productId, l.variantId) ? l.variantId : '',
          productUnitId: l.productUnitId, qty: l.qty, rate: l.rate,
          discount: l.discountPercent ? l.discountPercent : l.discountAmount || null, discountIsAmount: !l.discountPercent && l.discountAmount > 0,
          batchId: l.batchId ?? '', notes: l.notes ?? '', isReturn: l.isReturn,
          src: l.returnOfLineId ? sources.find((r) => r.lineId === l.returnOfLineId) ?? null : null,
        });
        return { ...draft, rateTyped: !!draft.src || this.listRate(draft, l.productUnitId) !== l.rate };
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
      const preview = await firstValueFrom(this.seriesApi.next(untracked(this.k).series, branchId, date));
      this.nextNo.set({ text: preview.text });
    } catch (error) {
      this.nextNo.set({ error: problemMessage(error) });
    }
  }
}
