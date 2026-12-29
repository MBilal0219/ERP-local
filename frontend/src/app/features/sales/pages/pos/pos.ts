import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, signal, untracked, viewChild } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { HttpErrorResponse } from '@angular/common/http';
import { lucideArrowLeft, lucideLayoutGrid, lucideMinus, lucidePlus, lucideScanBarcode, lucideShoppingCart, lucideTrash2 } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmInputGroupImports } from '@spartan-ng/helm/input-group';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { firstValueFrom } from 'rxjs';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PrintService } from '../../../../core/print/print.service';
import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { CashBankAccount, Party } from '../../../accounts/data-access/accounts.models';
import { today } from '../../../accounts/util/accounts.util';
import { BarcodesApi } from '../../../products/data-access/barcodes.api';
import { Product, ProductCategory, ProductListItem, ProductLookup, ProductsApi, ProductVariant } from '../../../products/data-access/products.api';
import { activeVariants, variantOf, variantPrice } from '../../../products/data-access/variants';
import { StockApi, Store } from '../../../stock/data-access/stock.api';
import { PriceList, ReturnableSaleLine, SaleListItem, SalePreview, SalesApi, SaveSale } from '../../data-access/sales.api';
import { round } from '../sale-form/sale-lines';
import { CarryBillDialog, CarryChoice } from '../../components/carry-bill-dialog/carry-bill-dialog';
import { CarriedBill, SaleCarry } from '../../data-access/sale-carry';

/** One bill line. A line coming back names the invoice line it was sold on when one has some left (`src`). */
interface PosLine {
  key: number;
  productId: string;
  /** '' = a plain product (its default variant). */
  variantId: string;
  productUnitId: string;
  name: string;
  /** The colour / size, if any. */
  option: string | null;
  sku: string;
  unitCode: string;
  qty: number;
  rate: number;
  isReturn: boolean;
  src: ReturnableSaleLine | null;
}

let nextKey = 1;
const ALL = '';

/**
 * /app/sales/pos — the touch screen for the counter: tap a category, tap products (or scan a code) into the bill, take payment and
 * print the receipt. The same sale invoice as the table form (/app/sales/invoices/new): Hold saves it as a draft, Pay saves and posts it.
 * The Return tab adds lines coming back (from the customer's newest invoice line with some left, else without an invoice when Sales
 * rules allow it), so an exchange is one bill.
 */
@Component({
  selector: 'app-pos-page',
  imports: [DecimalPipe, NgIcon, CarryBillDialog, HlmButtonImports, HlmDialogImports, HlmInputGroupImports, HlmScrollAreaImports, NgScrollbar, HlmSpinnerImports, HlmToggleGroupImports, EntitySelect, MoneyPipe, ShortcutKey],
  providers: [provideIcons({ lucideArrowLeft, lucideLayoutGrid, lucideMinus, lucidePlus, lucideScanBarcode, lucideShoppingCart, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pos.html',
  host: { class: 'flex flex-col gap-3' },
})
export class PosPage {
  private readonly api = inject(SalesApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly barcodesApi = inject(BarcodesApi);
  private readonly stockApi = inject(StockApi);
  private readonly accountsApi = inject(AccountsApi);
  private readonly printer = inject(PrintService);
  private readonly router = inject(Router);
  private readonly carry = inject(SaleCarry);
  private readonly tenderBox = viewChild<ElementRef<HTMLInputElement>>('tenderBox');

  protected readonly products = signal<ProductListItem[]>([]);
  protected readonly categories = signal<ProductCategory[]>([]);
  protected readonly details = signal<ReadonlyMap<string, Product>>(new Map());
  protected readonly stores = signal<Store[]>([]);
  protected readonly customers = signal<Party[]>([]);
  protected readonly cashBank = signal<CashBankAccount[]>([]);
  protected readonly held = signal<SaleListItem[]>([]);
  /** On hand in the store, in the base unit, by product; a product missing from it has none. */
  /** null = not known (no store, or no stock rights): the tiles show no count rather than "Out of stock". */
  protected readonly stock = signal<ReadonlyMap<string, number> | null>(null);
  /** The picked product's on hand by colour / size, in the base unit; null while it loads. */
  protected readonly variantStock = signal<ReadonlyMap<string, number> | 'unknown' | null>(null);
  protected readonly images = signal<ReadonlyMap<string, string>>(new Map());

  protected readonly storeId = signal('');
  protected readonly customerId = signal('');
  protected readonly priceList = signal<PriceList>('Retail');
  protected readonly allowNoInvoice = signal(true);
  protected readonly category = signal(ALL);
  protected readonly search = signal('');
  protected readonly scanning = signal(false);
  /** A product with colours / sizes: the dialog shows them until one is tapped. */
  protected readonly picking = signal<Product | null>(null);
  protected readonly mode = signal<'sale' | 'return'>('sale');
  protected readonly lines = signal<PosLine[]>([]);
  /** The held draft this bill was resumed from: Pay updates and posts it. */
  protected readonly heldId = signal<string | null>(null);
  protected readonly returnable = signal<ReturnableSaleLine[]>([]);
  protected readonly preview = signal<SalePreview | null>(null);

  protected readonly paying = signal(false);
  protected readonly accountId = signal('');
  /** '' = on credit (a customer only). */
  protected readonly method = signal<string>('');
  protected readonly tendered = signal('');
  protected readonly showHeld = signal(false);
  /** The ask before going to the table form with lines on the bill. */
  protected readonly carryOpen = signal(false);
  protected readonly busy = signal<'hold' | 'pay' | null>(null);

  protected readonly walkIn = computed(() => !this.customerId());
  protected readonly store = computed(() => this.stores().find((s) => s.id === this.storeId()) ?? null);
  protected readonly storeOptions = computed<EntityOption[]>(() => this.stores().filter((s) => s.isActive).map((s) => ({ id: s.id, label: s.name, hint: s.branchName })));
  protected readonly customerOptions = computed<EntityOption[]>(() =>
    this.customers().filter((c) => c.isActive).map((c) => ({ id: c.id, label: c.name, hint: [c.code, c.city].filter(Boolean).join(' · ') })));
  protected readonly accounts = computed(() => this.cashBank().filter((a) => a.isActive && !a.isFrozen));

  /** Products the store's branch sells. */
  private readonly sellable = computed(() => {
    const branch = this.store()?.branchId;
    return this.products().filter((p) => p.isActive && (!branch || p.branchIds.length === 0 || p.branchIds.includes(branch)));
  });
  /** Categories that hold something to sell, with their count. */
  protected readonly rail = computed(() => {
    const counts = new Map<string, number>();
    for (const p of this.sellable()) if (p.categoryId) counts.set(p.categoryId, (counts.get(p.categoryId) ?? 0) + 1);
    const cats = this.categories().filter((c) => counts.has(c.id)).map((c) => ({ id: c.id, name: c.name, count: counts.get(c.id)! }));
    return [{ id: ALL, name: 'All items', count: this.sellable().length }, ...cats];
  });
  protected readonly tiles = computed(() => {
    const cat = this.category();
    const q = this.search().trim().toLowerCase();
    return this.sellable().filter((p) => (cat === ALL || p.categoryId === cat)
      && (!q || p.name.toLowerCase().includes(q) || p.sku.toLowerCase().includes(q) || (p.barcodes ?? []).includes(q)));
  });
  /** The colours or sizes with their own price in the sale unit, as the line will get it. */
  protected readonly variantTiles = computed(() => {
    const p = this.picking();
    const unit = p?.units.find((u) => u.isActive && u.isSaleDefault) ?? p?.units.find((u) => u.isBase);
    const stock = this.variantStock();
    return activeVariants(p).map((v) => ({ ...v, price: p && unit ? variantPrice(p, unit, v, this.priceList()) : null, onHand: stock === null ? null : stock === 'unknown' ? undefined : stock.get(v.id) ?? 0 }));
  });

  /** The server's totals when its preview is in (tax by date and product), else the lines' own. */
  protected readonly sums = computed(() => {
    const sub = round(this.lines().reduce((s, l) => s + (l.isReturn ? -1 : 1) * l.qty * l.rate, 0), 2);
    const p = this.preview();
    const total = p?.total ?? sub;
    return { subtotal: p?.subtotal ?? sub, tax: p?.taxTotal ?? 0, total, refund: total < 0 };
  });
  protected readonly tenderedAmount = computed(() => Number(this.tendered() || 0));
  protected readonly change = computed(() => round(Math.max(0, this.tenderedAmount() - Math.abs(this.sums().total)), 2));

  private previewTimer: ReturnType<typeof setTimeout> | undefined;
  private previewSeq = 0;

  constructor() {
    effect(() => {
      const body = this.body(0);
      clearTimeout(this.previewTimer);
      const seq = ++this.previewSeq;
      if (!body) return this.preview.set(null);
      const id = untracked(this.heldId);
      this.previewTimer = setTimeout(() => this.api.preview(body, id).subscribe({
        next: (r) => seq === this.previewSeq && this.preview.set(r),
        error: () => seq === this.previewSeq && this.preview.set(null),
      }), 300);
    });
    effect(() => {
      const party = this.customerId() || null;
      const except = this.heldId();
      untracked(() => this.api.returnable(party, except).subscribe({ next: (r) => this.returnable.set(r), error: () => this.returnable.set([]) }));
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.previewTimer));
    liveRefresh([LiveTopics.products, LiveTopics.units], () => void this.loadProducts());
    liveRefresh([LiveTopics.parties], () => void this.loadCustomers());
    liveRefresh([LiveTopics.stock], () => void this.loadStock(this.storeId()));
    effect(() => void this.loadStock(this.storeId()));
    void this.loadProducts();
    void this.loadCustomers();
    const carried = this.carry.take();
    void this.loadSetup().then(() => carried && this.applyCarry(carried));
    void this.loadHeld();
  }

  // ------------------------------------------------------------------ picking

  protected pickCategory(id: string): void {
    this.category.set(id);
    this.picking.set(null);
  }

  protected async tap(p: ProductListItem): Promise<void> {
    const product = await this.ensureProduct(p.id);
    if (!product) return;
    if (product.scanRequired) {
      toast.error(`${product.name} is added by scanning its barcode`);
      return;
    }
    if (activeVariants(product).length) {
      this.picking.set(product);
      this.variantStock.set(null);
      const storeId = this.storeId();
      try {
        const rows = await firstValueFrom(this.stockApi.variants(product.id, storeId || null));
        if (this.picking() === product) this.variantStock.set(new Map(rows.map((r) => [r.variantId, r.qty])));
      } catch {
        if (this.picking() === product) this.variantStock.set('unknown');
      }
      return;
    }
    this.add(product, '', null);
  }

  protected pickVariant(v: ProductVariant): void {
    const product = this.picking();
    if (!product) return;
    this.picking.set(null);
    this.add(product, v.id, null);
  }

  /** Enter in the search box (a scanner types the code and Enter): a barcode or SKU adds its line; else the one tile left is tapped. */
  protected async searchEnter(): Promise<void> {
    const code = this.search().trim();
    if (!code || this.scanning()) return;
    this.scanning.set(true);
    try {
      const hit = await firstValueFrom(this.barcodesApi.lookup(code));
      this.search.set('');
      await this.scanned(hit);
    } catch (error) {
      if (!(error instanceof HttpErrorResponse && error.status === 404)) toast.error('Could not look up the code', { description: problemMessage(error) });
      else if (this.tiles().length === 1) { this.tap(this.tiles()[0]); this.search.set(''); }
      else if (!this.tiles().length) toast.error(`Nothing has the code ${code}`);
    } finally {
      this.scanning.set(false);
    }
  }

  private async scanned(hit: ProductLookup): Promise<void> {
    const product = await this.ensureProduct(hit.productId);
    if (product) this.add(product, hit.isDefault ? '' : hit.variantId, hit.productUnitId ?? null);
  }

  /** One more on the same line, else a new line: sold, or coming back on the Return tab. */
  private add(product: Product, variantId: string, unitId: string | null): void {
    const unit = (unitId ? product.units.find((u) => u.id === unitId) : undefined)
      ?? product.units.find((u) => u.isActive && u.isSaleDefault) ?? product.units.find((u) => u.isBase);
    if (!unit) return;
    const back = this.mode() === 'return';
    const src = back ? this.returnable().find((r) => r.productId === product.id && (!variantId || r.variantId === variantId) && this.leftOf(r) >= 1) ?? null : null;
    if (back && !src && !this.allowNoInvoice()) {
      toast.error(`No invoice of ${product.name} is left to take back`, { description: 'Sales rules allow returns only from an invoice.' });
      return;
    }
    const unitOf = src?.productUnitId ?? unit.id;
    const same = this.lines().find((l) => l.isReturn === back && l.productId === product.id && l.variantId === variantId && l.productUnitId === unitOf
      && (l.src?.lineId ?? null) === (src?.lineId ?? null));
    if (same) return this.step(same, 1);
    const rate = src?.rate ?? variantPrice(product, unit, variantOf(product, variantId), this.priceList());
    if (rate === null) {
      toast.error(`${product.name} has no ${this.priceList().toLowerCase()} price`, { description: 'Set it on the product, or sell it from the table form.' });
      return;
    }
    const variant = variantId ? variantOf(product, variantId) : null;
    this.lines.update((all) => [...all, {
      key: nextKey++, productId: product.id, variantId, productUnitId: unitOf, unitCode: src?.unitCode ?? unit.code,
      name: product.name, option: variant ? variant.name ?? variant.sku : null, sku: variant?.sku ?? product.sku, qty: 1, rate, isReturn: back, src,
    }]);
  }

  protected step(line: PosLine, by: number): void {
    this.setQty(line, round(line.qty + by, 3));
  }

  /** Typed in the qty box: only a number above 0 applies, so "0.5" can be typed through its "0". */
  protected typeQty(line: PosLine, raw: string): void {
    const qty = Number(raw);
    if (raw.trim() === '' || !Number.isFinite(qty) || qty <= 0) return;
    this.setQty(line, round(qty, 3));
  }

  /** Leaving the qty box: 0 takes the line off; anything else shows the line's quantity again. */
  protected leaveQty(line: PosLine, box: HTMLInputElement): void {
    if (box.value.trim() !== '' && Number(box.value) === 0) return this.removeLine(line);
    box.value = String(this.lines().find((l) => l.key === line.key)?.qty ?? line.qty);
  }

  private setQty(line: PosLine, qty: number): void {
    if (qty > line.qty && line.src && this.leftOf(line.src, line.key) < qty) {
      toast.error(`Only ${this.leftOf(line.src, line.key)} ${line.unitCode} of ${line.src.invoiceNo} is left to come back`);
      return;
    }
    this.lines.update((all) => (qty <= 0 ? all.filter((l) => l.key !== line.key) : all.map((l) => (l.key === line.key ? { ...l, qty } : l))));
  }

  protected removeLine(line: PosLine): void {
    this.lines.update((all) => all.filter((l) => l.key !== line.key));
  }

  /** What is left to come back on an invoice line, in its unit, less what other lines of this bill take. */
  private leftOf(src: ReturnableSaleLine, exceptKey: number | null = null): number {
    const here = this.lines().filter((l) => l.src?.lineId === src.lineId && l.key !== exceptKey).reduce((s, l) => s + l.qty, 0);
    return round((src.baseQty - src.returned) / src.factor - here, 3);
  }

  /** The server's stock check for line `index`: what the store has when it is short. */
  protected shortOf(index: number): number | null {
    const p = this.preview()?.lines.find((l) => l.lineNo === index + 1);
    return p?.short ? p.available : null;
  }

  protected setMode(value: unknown): void {
    if (value === 'sale' || value === 'return') this.mode.set(value);
  }

  protected clear(): void {
    this.lines.set([]);
    this.heldId.set(null);
    this.customerId.set('');
    this.paying.set(false);
    this.mode.set('sale');
  }

  // ------------------------------------------------------------------ hold and pay

  /** The invoice for the server; `received` from the pay pad (a walk-in always pays the whole total, set by the server). */
  private body(received: number): SaveSale | null {
    const lines = this.lines();
    if (!lines.length || !this.storeId()) return null;
    const walkIn = this.walkIn();
    return {
      kind: 'Invoice', customerPartyId: walkIn ? null : this.customerId(), walkInName: null, walkInPhone: null,
      storeId: this.storeId(), date: today(), priceList: this.priceList(), dueDate: null,
      customerRef: null, biltyNo: null, vehicleNo: null, notes: null, discount: 0, freight: 0,
      receivedAmount: walkIn ? 0 : received, receivedAccountId: walkIn || received !== 0 ? this.accountId() || null : null,
      lines: lines.map((l) => ({
        productId: l.productId, variantId: l.variantId || null, productUnitId: l.productUnitId, qty: l.qty, rate: l.rate,
        isReturn: l.isReturn, returnOfLineId: l.src?.lineId ?? null,
      })),
    };
  }

  protected openPay(): void {
    if (!this.lines().length) return;
    this.tendered.set('');
    this.method.set(this.accountId());   // cash first; a customer may pick On credit
    this.paying.set(true);
    setTimeout(() => this.tenderBox()?.nativeElement.focus());
  }

  /** Typed in the Received box: digits and one point. */
  protected typeTendered(box: HTMLInputElement): void {
    const [whole, ...rest] = box.value.replace(/[^0-9.]/g, '').split('.');
    const clean = (rest.length ? `${whole}.${rest.join('')}` : whole).slice(0, 12);
    box.value = clean;
    this.tendered.set(clean);
  }

  protected pickMethod(id: string): void {
    this.method.set(id);
    if (id) this.accountId.set(id);
  }

  protected key(k: string): void {
    this.tendered.update((t) => (k === 'back' ? t.slice(0, -1) : k === '.' && t.includes('.') ? t : (t + k).slice(0, 9)));
  }

  protected exact(): void {
    this.tendered.set(String(Math.abs(this.sums().total)));
  }

  // ------------------------------------------------------------------ to the table form

  protected toTable(): void {
    if (this.lines().length) this.carryOpen.set(true);
    else void this.router.navigateByUrl('/app/sales/invoices/new');
  }

  /** Take it along: a held bill is saved and opened for editing; a new one travels unsaved. Discard: the table form starts empty. */
  protected async carryTo(choice: CarryChoice): Promise<void> {
    this.carryOpen.set(false);
    if (choice === 'discard') {
      this.clear();
      return void this.router.navigateByUrl('/app/sales/invoices/new');
    }
    const held = this.heldId();
    if (held) {
      const body = this.body(0);
      if (!body) return;
      try {
        await firstValueFrom(this.api.update(held, body));
      } catch (error) {
        return toastError(error);
      }
      return void this.router.navigate(['/app/sales/invoices', held, 'edit']);
    }
    this.carry.put({
      customerPartyId: this.customerId() || null, storeId: this.storeId(), priceList: this.priceList(),
      lines: this.lines().map((l) => ({ productId: l.productId, variantId: l.variantId, productUnitId: l.productUnitId, qty: l.qty, rate: l.rate, isReturn: l.isReturn, src: l.src })),
    });
    void this.router.navigateByUrl('/app/sales/invoices/new');
  }

  /** A bill brought from the table form. */
  private async applyCarry(bill: CarriedBill): Promise<void> {
    await Promise.all(bill.lines.map((l) => this.ensureProduct(l.productId)));
    if (bill.storeId) this.storeId.set(bill.storeId);
    this.customerId.set(bill.customerPartyId ?? '');
    this.priceList.set(bill.priceList);
    this.lines.set(bill.lines.flatMap((l) => {
      const p = this.details().get(l.productId);
      if (!p) return [];
      const variant = l.variantId ? variantOf(p, l.variantId) : null;
      const unit = p.units.find((u) => u.id === l.productUnitId);
      return [{
        key: nextKey++, productId: l.productId, variantId: l.variantId, productUnitId: l.productUnitId, unitCode: l.src?.unitCode ?? unit?.code ?? '',
        name: p.name, option: variant && !variant.isDefault ? variant.name ?? variant.sku : null, sku: variant?.sku ?? p.sku,
        qty: l.qty, rate: l.rate, isReturn: l.isReturn, src: l.src,
      }];
    }));
    toast.success(`Bill brought over: ${this.lines().length} ${this.lines().length === 1 ? 'line' : 'lines'}`);
  }

  protected async hold(): Promise<void> {
    const body = this.body(0);
    if (!body || this.busy()) return;
    if (this.walkIn()) body.receivedAccountId = this.accountId() || null;
    this.busy.set('hold');
    try {
      const id = this.heldId();
      if (id) await firstValueFrom(this.api.update(id, body));
      else await firstValueFrom(this.api.create(body, false));
      toast.success('Bill held', { description: 'Resume it from Held bills.' });
      this.clear();
      void this.loadHeld();
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(null);
    }
  }

  protected async pay(): Promise<void> {
    if (this.busy()) return;
    const total = Math.abs(this.sums().total);
    const onCredit = !this.method();
    if (onCredit && this.walkIn()) return void toast.error('A walk-in pays now: choose cash or bank, or choose a customer for credit.');
    // A walk-in's bill is posted as paid in full: less in hand would put money in the books that is not in the till.
    if (this.walkIn() && this.tendered() && this.tenderedAmount() < total) {
      return void toast.error(`Take ${round(total - this.tenderedAmount(), 2).toLocaleString()} more`, { description: 'A walk-in pays the whole bill. Choose a customer to put the rest on credit.' });
    }
    const received = onCredit ? 0 : round(Math.min(this.tenderedAmount() || total, total), 2);
    const body = this.body(this.sums().refund ? -received : received);
    if (!body) return;
    if (!onCredit) body.receivedAccountId = this.method();
    this.busy.set('pay');
    try {
      const id = this.heldId();
      const sale = id
        ? (await firstValueFrom(this.api.update(id, body)), await firstValueFrom(this.api.post(id)))
        : await firstValueFrom(this.api.create(body, true));
      const change = this.change();
      toast.success(`${sale.invoiceNo} posted`, { description: change > 0 ? `Give back ${change.toLocaleString()} change.` : undefined });
      this.clear();
      void this.loadHeld();
      void this.loadStock(this.storeId());
      void this.printReceipt(sale.id);
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(null);
    }
  }

  /** The receipt template (80 mm, else 58 mm), else the report's default. */
  private async printReceipt(id: string): Promise<void> {
    try {
      const options = await firstValueFrom(this.printer.options('sales'));
      const receipt = options.templates.find((t) => t.paper === 'Thermal80') ?? options.templates.find((t) => t.paper === 'Thermal58');
      if ((await this.printer.print({ doc: 'sales', id }, { templateId: receipt?.id ?? null, values: {} })) === 'blocked')
        toast.error('The browser blocked the print window. Allow pop-ups for this site.');
    } catch (error) {
      toast.error('Could not print the receipt', { description: problemMessage(error) });
    }
  }

  protected async resume(item: SaleListItem): Promise<void> {
    this.showHeld.set(false);
    try {
      const s = await firstValueFrom(this.api.invoice(item.id));
      await Promise.all(s.lines.map((l) => this.ensureProduct(l.productId)));
      const sources = s.lines.some((l) => l.returnOfLineId) ? await firstValueFrom(this.api.returnable(s.customerPartyId, s.id)) : [];
      this.customerId.set(s.customerPartyId ?? '');
      this.storeId.set(s.storeId);
      this.priceList.set(s.priceList);
      if (s.receivedAccountId) this.accountId.set(s.receivedAccountId);
      this.lines.set(s.lines.map((l) => ({
        key: nextKey++, productId: l.productId, variantId: l.variantName ? l.variantId : '', productUnitId: l.productUnitId, unitCode: l.unitCode,
        name: l.productName, option: l.variantName, sku: this.skuOf(l.productId, l.variantName ? l.variantId : ''), qty: l.qty, rate: l.rate, isReturn: l.isReturn,
        src: l.returnOfLineId ? sources.find((r) => r.lineId === l.returnOfLineId) ?? null : null,
      })));
      this.heldId.set(s.id);
      this.paying.set(false);
    } catch (error) {
      toast.error('Could not open the held bill', { description: problemMessage(error) });
    }
  }

  protected async dropHeld(item: SaleListItem): Promise<void> {
    try {
      await firstValueFrom(this.api.remove(item.id));
      if (this.heldId() === item.id) this.clear();
      toast.success('Held bill deleted');
      void this.loadHeld();
    } catch (error) {
      toastError(error);
    }
  }

  // ------------------------------------------------------------------ loading

  private async loadHeld(): Promise<void> {
    try {
      this.held.set(await firstValueFrom(this.api.invoices({ status: 'Draft', kind: 'Invoice' })));
    } catch {
      this.held.set([]);
    }
  }

  private async loadProducts(): Promise<void> {
    try {
      const [products, categories] = await Promise.all([firstValueFrom(this.productsApi.list(false)), firstValueFrom(this.productsApi.categories())]);
      this.products.set(products);
      this.categories.set(categories.filter((c) => c.isActive));
      this.details.set(new Map());
      void this.loadImages(products);
    } catch (error) {
      toast.error('Could not read the products', { description: problemMessage(error) });
    }
  }

  private async loadStock(storeId: string): Promise<void> {
    if (!storeId) return this.stock.set(null);
    try {
      const report = await firstValueFrom(this.stockApi.balances({ storeId }));
      if (storeId === this.storeId()) this.stock.set(new Map(report.rows.map((r) => [r.productId, r.qty])));
    } catch {
      this.stock.set(null);   // without stock rights the tiles show no count
    }
  }

  // shortcut: one request per pictured product, fine for a shop's few hundred items; a thumbnail URL on the list when catalogues grow.
  private async loadImages(products: ProductListItem[]): Promise<void> {
    const found = await Promise.all(products.filter((p) => p.hasImage).map(async (p) => {
      try {
        return [p.id, (await firstValueFrom(this.productsApi.image(p.id)))?.dataUrl ?? ''] as const;
      } catch {
        return [p.id, ''] as const;
      }
    }));
    this.images.set(new Map(found.filter(([, url]) => url)));
  }

  /** Services have no stock: no count on their tile. */
  protected readonly stocked = (p: ProductListItem) => p.type !== 'Service';

  private async loadCustomers(): Promise<void> {
    try {
      this.customers.set(await firstValueFrom(this.accountsApi.parties('Customer')));
    } catch {
      this.customers.set([]);   // walk-in only
    }
  }

  private async loadSetup(): Promise<void> {
    try {
      const stores = await firstValueFrom(this.stockApi.stores());
      this.stores.set(stores);
      const first = stores.find((s) => s.isActive && s.kind === 'Finished') ?? stores.find((s) => s.isActive);
      if (first && !this.storeId()) this.storeId.set(first.id);
    } catch (error) {
      toast.error('Could not read the stores', { description: problemMessage(error) });
    }
    try {
      const settings = await firstValueFrom(this.api.settings());
      this.priceList.set(settings.defaultPriceList);
      this.allowNoInvoice.set(settings.returnWithoutInvoice);
    } catch {
      // Retail, and returns as the server decides
    }
    try {
      const accounts = (await firstValueFrom(this.accountsApi.cashBank())).accounts;
      this.cashBank.set(accounts);
      const cash = accounts.find((a) => a.isActive && !a.isFrozen && a.type === 'Cash');
      if (cash) this.accountId.set(cash.id);
    } catch {
      this.cashBank.set([]);   // without cash & bank rights: credit only
    }
  }

  private async ensureProduct(id: string): Promise<Product | null> {
    const known = this.details().get(id);
    if (known) return known;
    try {
      const product = await firstValueFrom(this.productsApi.get(id));
      this.details.update((m) => new Map(m).set(id, product));
      return product;
    } catch (error) {
      toast.error('Could not read the product', { description: problemMessage(error) });
      return null;
    }
  }

  private skuOf(productId: string, variantId: string): string {
    const p = this.details().get(productId);
    return (variantId && p ? variantOf(p, variantId)?.sku : null) ?? p?.sku ?? '';
  }

  protected readonly keys = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '.', '0', 'back'];
  protected readonly initials = (name: string) => name.split(/\s+/).slice(0, 2).map((w) => w[0] ?? '').join('').toUpperCase();
}
