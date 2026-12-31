import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { Permissions } from '../../../../core/permissions/permissions';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { SelectImports } from '../../../../shared/components/select/select';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { STOCK_DOCUMENT_KINDS, StockApi, StockDocumentKind, StockDocumentListItem, stockDocumentLabel } from '../../data-access/stock.api';

/** /app/stock/documents — opening stock, transfers and stock counts. Posted when saved; never edited. */
@Component({
  selector: 'app-stock-documents-page',
  imports: [SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Stock documents" description="Opening stock, transfers between stores and branches, and stock counts.">
      <app-live-pulse [at]="updatedAt()" />
      @for (k of kinds; track k.slug) {
        <a hlmBtn [variant]="k.slug === 'opening' ? 'default' : 'outline'" [routerLink]="['/app/stock/documents/new', k.slug]"
          *hasPermission="Permissions.Stock.Post">{{ k.label }}</a>
      }
    </app-page-header>
    <app-data-grid [prefetch]="prefetch" [search]="false" [rows]="rows()" [columns]="columns" [loading]="docs.loading()" [error]="docs.error()" [rowId]="rowId"
      emptyTitle="No stock documents" emptyDescription="Start with opening stock: what you have in each store today, at its cost."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search number, store…" aria-label="Search documents"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="stock-doc-kind" class="w-full sm:w-44" aria-label="Kind" [value]="kind() ?? ''" (valueChange)="kind.set($any($event) || null)">
          <app-option value="">All documents</app-option>
          @for (x of kinds; track x.kind) {
            <app-option [value]="x.kind">{{ x.label }}</app-option>
          }
        </app-select>
      </div>
    </app-data-grid>
  `,
})
export class StockDocumentsPage {
  private readonly api = inject(StockApi);
  private readonly router = inject(Router);

  protected readonly Permissions = Permissions;
  protected readonly kinds = STOCK_DOCUMENT_KINDS;
  protected readonly kind = signal<StockDocumentKind | null>(null);
  protected readonly search = signal('');
  protected readonly docs = new ResourceState<StockDocumentListItem[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.docs.data()?.filter((d) =>
      !term || `${d.docNo} ${d.storeName} ${d.toStoreName ?? ''} ${d.toBranchName ?? ''} ${d.voucherNo ?? ''} ${d.notes ?? ''}`.toLowerCase().includes(term)) ?? null;
  });

  protected readonly rowId = ({ data }: { data: StockDocumentListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.stock, LiveTopics.stores], () => this.docs.refresh(this.query()));
  protected readonly columns: ColDef<StockDocumentListItem>[] = [
    { headerName: 'Number', field: 'docNo', minWidth: 150, maxWidth: 190, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    {
      headerName: 'Kind', colId: 'kind', minWidth: 130, maxWidth: 160, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? [{ text: stockDocumentLabel(data.kind), variant: data.kind === 'Adjustment' ? 'warning' : 'info' }] : []),
    },
    {
      headerName: 'Store', colId: 'store', minWidth: 200, valueGetter: ({ data }) => (data ? (data.toStoreName ? `${data.storeName} → ${data.toStoreName}${data.toBranchName ? ` (${data.toBranchName})` : ''}` : data.storeName) : ''),
    },
    { headerName: 'Lines', field: 'lines', type: 'rightAligned', minWidth: 80, maxWidth: 100, cellClass: 'text-end tabular-nums' },
    {
      headerName: 'Value', field: 'value', type: 'rightAligned', minWidth: 130, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => formatMoney(value, '', false),
    },
    { headerName: 'Voucher', field: 'voucherNo', minWidth: 130, maxWidth: 170, cellClass: 'bidi-ltr', valueFormatter: ({ value }) => value ?? '—' },
    { headerName: 'Notes', field: 'notes', minWidth: 140, tooltipField: 'notes' },
  ];

  /** Resting on a row reads its document into the cache: the click opens it at once. */
  protected readonly prefetch = (row: { id: string }) => this.api.document(row.id);

  constructor() {
    effect(() => {
      this.kind();
      untracked(() => void this.reload());
    });
  }

  protected reload(): Promise<void> {
    return this.docs.load(this.query());
  }

  protected open(doc: StockDocumentListItem): void {
    void this.router.navigate(['/app/stock/documents', doc.id]);
  }

  private query() {
    return this.api.documents(this.kind());
  }
}
