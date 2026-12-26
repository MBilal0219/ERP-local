import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { BadgeCell, BadgeCellValue } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatQty } from '../../../products/data-access/units.api';
import { BatchExpiryRow, ExpiryStatus, StockApi, Store } from '../../data-access/stock.api';

const BADGES: Record<ExpiryStatus, BadgeCellValue> = {
  Expired: { text: 'Expired', variant: 'danger' },
  Near: { text: 'Near expiry', variant: 'warning' },
  Ok: { text: 'OK', variant: 'success' },
};

/**
 * /app/stock/expiry — batch expiry (eas-accounts' BATCH_EXPIRY report): open stock of dated batches, nearest expiry first,
 * marked expired, near expiry (Inventory control's days) or OK. A row opens the product's stock.
 */
@Component({
  selector: 'app-batch-expiry-page',
  imports: [HlmTabsImports, DataGrid, PageHeader, SelectImports, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Batch expiry" description="Stock in dated batches, nearest expiry first." />
    <div class="grid gap-4 sm:grid-cols-3">
      <app-stat-card label="Expired" icon="lucideCircleSlash" [value]="count('Expired')" [alert]="count('Expired') !== '0' && count('Expired') !== '—'" />
      <app-stat-card label="Near expiry" icon="lucideCalendarClock" [value]="count('Near')" />
      <app-stat-card label="OK" [value]="count('Ok')" />
    </div>
    <app-data-grid [rows]="shown()" [columns]="columns" [loading]="loading()" [error]="error()" [rowId]="rowId"
      emptyTitle="No dated batch in stock" emptyDescription="Batches get an expiry on opening stock and purchases." (retry)="load()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <div hlmTabs [tab]="status()" (tabActivated)="status.set($any($event))">
          <div hlmTabsList aria-label="Status">
            <button hlmTabsTrigger="">All</button>
            <button hlmTabsTrigger="Expired">Expired</button>
            <button hlmTabsTrigger="Near">Near expiry</button>
          </div>
        </div>
        <app-select selectId="expiry-store" class="w-full sm:w-48" aria-label="Store" [value]="storeId()" (valueChange)="setStore($any($event) ?? '')">
          <app-option value="">All stores</app-option>
          @for (s of stores(); track s.id) {
            <app-option [value]="s.id">{{ s.name }}</app-option>
          }
        </app-select>
      </div>
    </app-data-grid>
  `,
})
export class BatchExpiryPage {
  private readonly api = inject(StockApi);
  private readonly router = inject(Router);

  protected readonly rows = signal<BatchExpiryRow[] | null>(null);
  protected readonly stores = signal<Store[]>([]);
  protected readonly storeId = signal('');
  protected readonly status = signal<'' | ExpiryStatus>('');
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly shown = computed(() => {
    const status = this.status();
    const rows = this.rows();
    return rows && status ? rows.filter((r) => r.status === status) : rows;
  });
  protected readonly rowId = ({ data }: { data: BatchExpiryRow }) => `${data.batchId}|${data.storeId}`;

  protected readonly columns: ColDef<BatchExpiryRow>[] = [
    { headerName: 'Status', colId: 'status', maxWidth: 140, cellRenderer: BadgeCell, valueGetter: ({ data }) => (data ? BADGES[data.status] : null),
      comparator: (a: BadgeCellValue, b: BadgeCellValue) => a.text.localeCompare(b.text) },
    { headerName: 'Expiry', field: 'expiry', minWidth: 120, maxWidth: 140, valueFormatter: ({ value }) => formatAppDate(value) },
    { headerName: 'Days left', field: 'daysLeft', type: 'numericColumn', maxWidth: 120, cellClass: 'tabular-nums',
      valueFormatter: ({ value }) => (value < 0 ? `${-value} ago` : `${value}`) },
    { headerName: 'Product', colId: 'product', minWidth: 200, valueGetter: ({ data }) => (data ? `${data.productName}${data.variantName ? ` · ${data.variantName}` : ''}` : '') },
    { headerName: 'SKU', field: 'sku', minWidth: 110, maxWidth: 150, cellClass: 'bidi-ltr' },
    { headerName: 'Batch', field: 'batchNo', minWidth: 120, cellClass: 'bidi-ltr' },
    { headerName: 'Store', field: 'storeName', minWidth: 140 },
    { headerName: 'Mfg', colId: 'mfg', minWidth: 110, maxWidth: 130, valueGetter: ({ data }) => formatAppDate(data?.mfgDate), hide: true },
    { headerName: 'Quantity', colId: 'qty', type: 'numericColumn', minWidth: 120, cellClass: 'tabular-nums',
      valueGetter: ({ data }) => (data ? `${formatQty(data.qty)} ${data.baseUnitCode}` : '') },
    { headerName: 'Value', field: 'value', type: 'numericColumn', minWidth: 120, cellClass: 'tabular-nums',
      valueFormatter: ({ value }) => (value as number)?.toLocaleString('en-PK', { maximumFractionDigits: 0 }) },
  ];

  constructor() {
    liveRefresh([LiveTopics.stock, LiveTopics.products], () => this.load());
    liveRefresh([LiveTopics.stores], () => this.loadStores());
    void this.load();
    void this.loadStores();
  }

  protected count(status: ExpiryStatus): string {
    const rows = this.rows();
    return rows ? String(rows.filter((r) => r.status === status).length) : '—';
  }

  protected setStore(id: string): void {
    this.storeId.set(id);
    void this.load();
  }

  protected open(row: BatchExpiryRow): void {
    void this.router.navigate(['/app/stock/on-hand', row.productId]);
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      this.rows.set(await firstValueFrom(this.api.expiry(this.storeId() || undefined)));
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  private async loadStores(): Promise<void> {
    try {
      this.stores.set(await firstValueFrom(this.api.stores()));
    } catch {
      // the store filter just stays empty
    }
  }
}
