import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { DateRange, DateSpan } from '../../../accounts/components/date-range/date-range';
import { fiscalYearStart, today } from '../../../accounts/util/accounts.util';
import { Product, ProductsApi, productTypeLabel } from '../../../products/data-access/products.api';
import { formatQty } from '../../../products/data-access/units.api';
import { docTypeLabel, StockApi, StockBatchRow, StockMovementReport, Store } from '../../data-access/stock.api';

/** Ledger rows written by this module's own documents link to them; later modules link to theirs. */
const STOCK_DOC_TYPES = new Set(['OPENING', 'TRANSFER_OUT', 'TRANSFER_IN', 'ADJUSTMENT']);

/**
 * /app/stock/on-hand/:productId — one product's batches (each at its own cost, oldest first: the order issues take them)
 * and its stock card: every movement with the running quantity and value.
 */
@Component({
  selector: 'app-product-stock-page',
  imports: [
    RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmScrollAreaImports, HlmSkeletonImports,
    HlmTableImports, SelectImports, AppDatePipe, DateRange, EmptyState, LivePulse, MoneyPipe, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (productError(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the product" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/stock/on-hand">Back to stock</a>
      </app-empty-state>
    } @else {
      <app-page-header [title]="product()?.name ?? 'Product stock'"
        [description]="product() ? product()!.sku + ' · ' + typeLabel(product()!) + ' · stock in ' + product()!.baseUnitCode : null">
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/stock/on-hand">Back</a>
        @if (product(); as p) {
          <a hlmBtn variant="outline" [routerLink]="['/app/products/items', p.id]">Open product</a>
        }
      </app-page-header>

      <div class="flex flex-wrap items-end gap-3">
        <div hlmField class="w-full sm:w-64">
          <label hlmFieldLabel for="product-stock-store">Store</label>
          <app-select selectId="product-stock-store" [value]="storeId()" (valueChange)="storeId.set($event ?? '')">
            <app-option value="">All stores</app-option>
            @for (s of stores.data() ?? []; track s.id) {
              <app-option [value]="s.id">{{ s.name }}{{ multiBranch() ? ' · ' + s.branchName : '' }}</app-option>
            }
          </app-select>
        </div>
        <div class="text-sm tabular-nums">
          In stock <b>{{ fmt(inStock().qty) }} {{ unit() }}</b> · Value <b>{{ inStock().value | money }}</b>
        </div>
      </div>

      @if (byVariant().length) {
        <section hlmCard>
          <div hlmCardHeader>
            <h2 hlmCardTitle>Colours & sizes</h2>
            <p hlmCardDescription>Stock of each variant{{ storeId() ? ' in this store' : '' }}.</p>
          </div>
          <div hlmCardContent>
            <table hlmTable data-testid="product-stock-variants">
              <thead hlmTHead>
                <tr hlmTr><th hlmTh>Variant</th><th hlmTh>SKU</th><th hlmTh class="text-end">In stock</th><th hlmTh class="text-end">Value</th></tr>
              </thead>
              <tbody hlmTBody>
                @for (v of byVariant(); track v.id) {
                  <tr hlmTr [class.text-muted-foreground]="v.qty === 0">
                    <td hlmTd class="font-medium">{{ v.name }}</td>
                    <td hlmTd class="bidi-ltr">{{ v.sku }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums font-medium">{{ fmt(v.qty) }} {{ unit() }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ v.value | money: '' : false }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </section>
      }

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle>Batches</h2>
          <p hlmCardDescription>Each receipt is a batch at its own cost. Issues take the oldest batch first, or the nearest expiry first when Inventory control says so.</p>
          <div hlmCardAction>
            <div hlmField orientation="horizontal">
              <hlm-checkbox inputId="batches-empty" [checked]="includeEmpty()" (checkedChange)="includeEmpty.set($event === true)" />
              <label hlmFieldLabel for="batches-empty">Show used up</label>
            </div>
          </div>
        </div>
        <div hlmCardContent>
          @if (batches.loading() && !batches.data()) {
            <hlm-skeleton class="h-24 w-full" />
          } @else if ((batches.data() ?? []).length === 0) {
            <p class="text-muted-foreground text-sm">No batches{{ storeId() ? ' in this store' : '' }}.</p>
          } @else {
            <ng-scrollbar hlm orientation="horizontal">
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr>
                    <th hlmTh>Batch</th>
                    @if (byVariant().length) {
                      <th hlmTh>Colour / size</th>
                    }
                    <th hlmTh>Received</th><th hlmTh>From</th><th hlmTh>Store</th>
                    <th hlmTh class="text-end">Cost / {{ unit() }}</th><th hlmTh class="text-end">Received</th>
                    <th hlmTh class="text-end">In stock</th><th hlmTh class="text-end">Value</th>
                    @if (canPrint()) {
                      <th hlmTh><span class="sr-only">Labels</span></th>
                    }
                  </tr>
                </thead>
                <tbody hlmTBody>
                  @for (b of batches.data(); track b.batchId + b.storeId) {
                    <tr hlmTr [class.text-muted-foreground]="b.qty === 0">
                      <td hlmTd class="bidi-ltr font-medium">{{ b.batchNo }}</td>
                      @if (byVariant().length) {
                        <td hlmTd>{{ b.variantName ?? '—' }}</td>
                      }
                      <td hlmTd>{{ b.receivedDate | appDate }}</td>
                      <td hlmTd>{{ docType(b.sourceType) }}{{ b.sourceDocNo ? ' · ' + b.sourceDocNo : '' }}</td>
                      <td hlmTd>{{ b.storeName }}{{ multiBranch() ? ' · ' + b.branchName : '' }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ b.unitCost | money: '' : false }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(b.qtyReceived) }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums font-medium">{{ fmt(b.qty) }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ b.value | money: '' : false }}</td>
                      @if (canPrint()) {
                        <td hlmTd class="text-end">
                          <a hlmBtn variant="ghost" size="sm" routerLink="/app/products/print-labels" [queryParams]="{ source: 'batch', id: b.batchId }"
                            [attr.aria-label]="'Print labels for batch ' + b.batchNo">Labels</a>
                        </td>
                      }
                    </tr>
                  }
                </tbody>
              </table>
            </ng-scrollbar>
          }
        </div>
      </section>

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle>Stock card</h2>
          <p hlmCardDescription>Every movement in and out, with the running balance.</p>
        </div>
        <div hlmCardContent class="flex flex-col gap-3">
          <app-date-range [(span)]="span" />
          @if (card.error(); as message) {
            <p class="text-destructive text-sm">{{ message }}</p>
          } @else if (card.data(); as c) {
            <ng-scrollbar hlm orientation="horizontal">
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr>
                    <th hlmTh>Date</th><th hlmTh>Document</th><th hlmTh>Store</th><th hlmTh>Batch</th>
                    <th hlmTh class="text-end">In</th><th hlmTh class="text-end">Out</th><th hlmTh class="text-end">Cost</th>
                    <th hlmTh class="text-end">Balance</th><th hlmTh class="text-end">Value</th>
                  </tr>
                </thead>
                <tbody hlmTBody>
                  <tr hlmTr class="text-muted-foreground">
                    <td hlmTd colspan="7">Opening balance</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(c.openingQty) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ c.openingValue | money: '' : false }}</td>
                  </tr>
                  @for (m of c.rows; track m.seq) {
                    <tr hlmTr>
                      <td hlmTd>{{ m.date | appDate }}</td>
                      <td hlmTd>
                        @if (isStockDoc(m.docType)) {
                          <a class="underline" [routerLink]="['/app/stock/documents', m.docId]">{{ m.docNo }}</a>
                        } @else {
                          {{ m.docNo }}
                        }
                        <span class="text-muted-foreground block text-xs">{{ docType(m.docType) }}</span>
                      </td>
                      <td hlmTd>{{ m.storeName }}</td>
                      <td hlmTd class="bidi-ltr">{{ m.batchNo }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ m.qtyIn ? fmt(m.qtyIn) : '' }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ m.qtyOut ? fmt(m.qtyOut) : '' }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ m.unitCost | money: '' : false }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums font-medium">{{ fmt(m.balanceQty) }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ m.balanceValue | money: '' : false }}</td>
                    </tr>
                  } @empty {
                    <tr hlmTr><td hlmTd colspan="9" class="text-muted-foreground">No movements in these dates.</td></tr>
                  }
                  <tr hlmTr class="font-medium">
                    <td hlmTd colspan="7">Closing balance</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(c.closingQty) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ c.closingValue | money: '' : false }}</td>
                  </tr>
                </tbody>
              </table>
            </ng-scrollbar>
          } @else {
            <hlm-skeleton class="h-24 w-full" />
          }
        </div>
      </section>
    }
  `,
})
export class ProductStockPage {
  private readonly api = inject(StockApi);
  private readonly products = inject(ProductsApi);
  protected readonly canPrint = inject(PermissionService).can(Permissions.Barcodes.Print);

  readonly productId = input.required<string>();
  /** ?store= from Stock on hand's "By store" view. */
  readonly store = input<string | undefined>();

  protected readonly product = signal<Product | null>(null);
  protected readonly productError = signal<string | null>(null);
  protected readonly storeId = signal('');
  protected readonly includeEmpty = signal(false);
  protected readonly span = signal<DateSpan>({ from: fiscalYearStart(today()), to: today() });
  protected readonly stores = new ResourceState<Store[]>();
  protected readonly batches = new ResourceState<StockBatchRow[]>();
  protected readonly card = new ResourceState<StockMovementReport>();

  protected readonly unit = computed(() => this.product()?.baseUnitCode ?? '');
  protected readonly multiBranch = computed(() => new Set((this.stores.data() ?? []).map((s) => s.branchId)).size > 1);
  protected readonly inStock = computed(() =>
    (this.batches.data() ?? []).reduce((t, b) => ({ qty: t.qty + b.qty, value: t.value + b.value }), { qty: 0, value: 0 }));
  /** A product with colours or sizes: its stock per variant, every active variant listed (zero too). */
  protected readonly byVariant = computed(() => {
    const product = this.product();
    const batches = this.batches.data() ?? [];
    if (!product || !product.variants.some((v) => !v.isDefault)) return [];
    const rows = new Map(product.variants.filter((v) => !v.isDefault && v.isActive).map((v) => [v.id, { id: v.id, name: v.name ?? v.sku, sku: v.sku, qty: 0, value: 0 }]));
    for (const b of batches) {
      const v = product.variants.find((x) => x.id === b.variantId);
      const row = rows.get(b.variantId) ?? { id: b.variantId, name: v?.name ?? 'No colour / size', sku: v?.sku ?? '', qty: 0, value: 0 };
      rows.set(b.variantId, { ...row, qty: row.qty + b.qty, value: Math.round((row.value + b.value) * 100) / 100 });
    }
    return [...rows.values()];
  });
  protected readonly updatedAt = liveRefresh([LiveTopics.stock, LiveTopics.products], () => this.refresh());

  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);
  protected readonly docType = docTypeLabel;
  protected readonly isStockDoc = (t: string) => STOCK_DOC_TYPES.has(t);
  protected readonly typeLabel = (p: Product) => productTypeLabel(p.type);

  constructor() {
    void this.stores.load(this.api.stores());
    effect(() => {
      const store = this.store();
      untracked(() => this.storeId.set(store ?? ''));
    });
    effect(() => {
      const id = this.productId();
      untracked(() => void this.loadProduct(id));
    });
    effect(() => {
      this.productId();
      this.storeId();
      this.includeEmpty();
      untracked(() => void this.batches.load(this.batchQuery()));
    });
    effect(() => {
      this.productId();
      this.storeId();
      this.span();
      untracked(() => void this.card.load(this.cardQuery()));
    });
  }

  private batchQuery() {
    return this.api.batches(this.productId(), this.storeId() || null, this.includeEmpty());
  }

  private cardQuery() {
    const { from, to } = this.span();
    return this.api.movements(this.productId(), this.storeId() || null, from, to);
  }

  private async loadProduct(id: string): Promise<void> {
    try {
      this.productError.set(null);
      this.product.set(await firstValueFrom(this.products.get(id)));
    } catch (error) {
      this.productError.set(problemMessage(error));
    }
  }

  private async refresh(): Promise<void> {
    await Promise.all([this.batches.refresh(this.batchQuery()), this.card.refresh(this.cardQuery())]);
  }
}
