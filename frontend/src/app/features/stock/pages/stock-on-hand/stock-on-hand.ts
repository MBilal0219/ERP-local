import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from 'ag-grid-community';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { Permissions } from '../../../../core/permissions/permissions';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PRODUCT_TYPES, ProductType, productTypeLabel } from '../../../products/data-access/products.api';
import { formatQty } from '../../../products/data-access/units.api';
import { Store, StockApi, StockBalanceReport, StockBalanceRow } from '../../data-access/stock.api';

/** /app/stock/on-hand — what is in stock, where, and what it is worth (module 07 step 4). A row opens the product's batches. */
@Component({
  selector: 'app-stock-on-hand-page',
  imports: [RouterLink, HlmButtonImports, HlmInputImports, SelectImports, HasPermissionDirective, DataGrid, LivePulse, MoneyPipe, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Stock on hand" description="Quantity and value of every product, from its batches. Open a product for its batches and stock card.">
      <app-live-pulse [at]="updatedAt()" />
      <a hlmBtn variant="outline" routerLink="/app/stock/documents/new/count" *hasPermission="Permissions.Stock.Post">Stock count</a>
      <a hlmBtn routerLink="/app/stock/documents/new/opening" *hasPermission="Permissions.Stock.Post">Opening stock</a>
    </app-page-header>
    <div class="flex flex-wrap items-center gap-2">
      <div class="flex gap-2" role="group" aria-label="Show">
        <button hlmBtn size="sm" type="button" [variant]="byStore() ? 'outline' : 'default'" (click)="byStore.set(false)">By product</button>
        <button hlmBtn size="sm" type="button" [variant]="byStore() ? 'default' : 'outline'" (click)="byStore.set(true)">By store</button>
      </div>
      <div class="ms-auto flex w-full flex-wrap gap-2 sm:w-auto">
        <app-select selectId="stock-store" class="w-full sm:w-56" aria-label="Store" [value]="storeId()" (valueChange)="storeId.set($event ?? '')">
          <app-option value="">All stores</app-option>
          @for (s of stores.data() ?? []; track s.id) {
            <app-option [value]="s.id">{{ storeLabel(s) }}</app-option>
          }
        </app-select>
        <app-select selectId="stock-type" class="w-full sm:w-44" aria-label="Type" [value]="type()" (valueChange)="type.set($event ?? '')">
          <app-option value="">All types</app-option>
          @for (t of types; track t.value) {
            <app-option [value]="t.value">{{ t.label }}</app-option>
          }
        </app-select>
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search SKU, name…" aria-label="Search stock"
          [value]="search()" (input)="search.set($any($event.target).value)" />
      </div>
    </div>
    <app-data-grid [rows]="rows()" [columns]="columns()" [loading]="report.loading()" [error]="report.error()" [rowId]="rowId"
      emptyTitle="No stock yet" emptyDescription="Enter opening stock, or receive goods once purchasing is on."
      (retry)="reload()" (rowClicked)="open($event)" />
    <p class="text-sm tabular-nums" aria-live="polite">
      {{ rows()?.length ?? 0 }} rows · Stock value <b data-testid="stock-total">{{ total() | money }}</b>
    </p>
  `,
})
export class StockOnHandPage {
  private readonly api = inject(StockApi);
  private readonly router = inject(Router);

  protected readonly Permissions = Permissions;
  protected readonly types = PRODUCT_TYPES;
  protected readonly byStore = signal(false);
  protected readonly storeId = signal('');
  protected readonly type = signal<ProductType | ''>('');
  protected readonly search = signal('');
  protected readonly report = new ResourceState<StockBalanceReport>();
  protected readonly stores = new ResourceState<Store[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    const type = this.type();
    return this.report.data()?.rows.filter((r) =>
      (!type || r.type === type) && (!term || `${r.sku} ${r.name} ${r.categoryPath ?? ''} ${r.variants.map((v) => `${v.sku} ${v.name ?? ''}`).join(' ')}`.toLowerCase().includes(term))) ?? null;
  });
  protected readonly total = computed(() => (this.rows() ?? []).reduce((sum, r) => sum + r.value, 0));

  protected readonly rowId = ({ data }: { data: StockBalanceRow }) => `${data.productId}:${data.storeId ?? ''}`;
  protected readonly updatedAt = liveRefresh([LiveTopics.stock, LiveTopics.products, LiveTopics.stores], () => this.refresh());

  protected readonly columns = computed<ColDef<StockBalanceRow>[]>(() => [
    { headerName: 'SKU', field: 'sku', minWidth: 110, maxWidth: 150, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Product', field: 'name', minWidth: 200, flex: 1.6, tooltipField: 'name' },
    {
      headerName: 'Type', colId: 'type', minWidth: 130, maxWidth: 190, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? [
        { text: productTypeLabel(data.type), variant: 'info' },
        ...(data.low ? [{ text: 'Low', variant: 'warning' }] : []),
      ] : []),
    },
    ...(this.byStore()
      ? [
          { headerName: 'Store', field: 'storeName', minWidth: 140, flex: 1 } as ColDef<StockBalanceRow>,
          ...(this.multiBranch() ? [{ headerName: 'Branch', field: 'branchName', minWidth: 130, flex: 0.8 } as ColDef<StockBalanceRow>] : []),
        ]
      : []),
    {
      headerName: 'Quantity', colId: 'qty', type: 'rightAligned', minWidth: 130, cellClass: 'ag-right-aligned-cell bidi-ltr tabular-nums',
      valueGetter: ({ data }) => data?.qty ?? null,
      valueFormatter: ({ value, data }) => (value === null || value === undefined ? '' : `${formatQty(value)} ${data?.baseUnitCode ?? ''}`),
    },
    {
      headerName: 'Colours & sizes', colId: 'variants', minWidth: 200, flex: 1.4, sortable: false,
      valueGetter: ({ data }) => (data?.variants ?? []).map((v) => `${v.name ?? 'No colour / size'} ${formatQty(v.qty)}`).join(' · '),
      tooltipValueGetter: ({ value }) => value,
    },
    {
      headerName: 'Avg cost', colId: 'avgCost', type: 'rightAligned', minWidth: 120, cellClass: 'ag-right-aligned-cell bidi-ltr tabular-nums',
      valueGetter: ({ data }) => data?.avgCost ?? null,
      valueFormatter: ({ value, data }) => (value === null || value === undefined ? '—' : `${formatMoney(value, '', false)} / ${data?.baseUnitCode}`),
    },
    {
      headerName: 'Value', field: 'value', type: 'rightAligned', minWidth: 130, cellClass: 'ag-right-aligned-cell bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => formatMoney(value, '', false),
    },
    { headerName: 'Batches', field: 'batches', type: 'rightAligned', minWidth: 90, maxWidth: 110, cellClass: 'ag-right-aligned-cell tabular-nums' },
  ]);

  private readonly multiBranch = computed(() => new Set((this.stores.data() ?? []).map((s) => s.branchId)).size > 1);

  constructor() {
    void this.stores.load(this.api.stores());
    effect(() => {
      this.byStore();
      this.storeId();
      untracked(() => void this.reload());
    });
  }

  protected storeLabel(store: Store): string {
    return this.multiBranch() ? `${store.name} · ${store.branchName}` : store.name;
  }

  protected reload(): Promise<void> {
    return this.report.load(this.query());
  }

  protected open(row: StockBalanceRow): void {
    void this.router.navigate(['/app/stock/on-hand', row.productId], { queryParams: row.storeId ? { store: row.storeId } : {} });
  }

  private query() {
    return this.api.balances({ byStore: this.byStore(), storeId: this.storeId() || null });
  }

  private async refresh(): Promise<void> {
    await Promise.all([this.report.refresh(this.query()), this.stores.refresh(this.api.stores())]);
  }
}
