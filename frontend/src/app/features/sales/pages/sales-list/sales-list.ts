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
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { SALE_STATUSES, SaleListItem, saleStatus, SaleStatus, SalesApi } from '../../data-access/sales.api';

const amount = ({ value }: { value: number | null | undefined }) => (value === null || value === undefined ? '—' : formatMoney(value, '', false));

/** /app/sales/invoices — every sale invoice: drafts to finish, posted ones with profit and what is still to come in, cancelled ones. */
@Component({
  selector: 'app-sales-list-page',
  imports: [SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, MoneyPipe, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Sales invoices" description="Goods sold out of stock, the profit on each invoice, and what customers still owe on it.">
      <app-live-pulse [at]="updatedAt()" />
      <a hlmBtn routerLink="/app/sales/invoices/new" *hasPermission="Permissions.Sales.Manage">New sale</a>
    </app-page-header>
    <app-data-grid [search]="false" [rows]="rows()" [columns]="columns" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId"
      emptyTitle="No sales yet" emptyDescription="Make an invoice: the goods leave stock at their cost and the customer's account shows what they owe."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search customer, number…" aria-label="Search sales"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="sales-status" class="w-full sm:w-44" aria-label="Status" [value]="status() ?? ''" (valueChange)="status.set($any($event) || null)">
          <app-option value="">All statuses</app-option>
          @for (x of statuses; track x.value) {
            <app-option [value]="x.value">{{ x.label }}</app-option>
          }
        </app-select>
        <span class="text-muted-foreground flex h-9 items-center gap-4 text-sm tabular-nums" aria-live="polite">
          <span>Profit <b class="text-foreground">{{ profit() | money }}</b></span>
          <span>To receive <b class="text-foreground">{{ owed() | money }}</b></span>
        </span>
      </div>
    </app-data-grid>
  `,
})
export class SalesListPage {
  private readonly api = inject(SalesApi);
  private readonly router = inject(Router);

  protected readonly Permissions = Permissions;
  protected readonly statuses = SALE_STATUSES;
  protected readonly status = signal<SaleStatus | null>(null);
  protected readonly search = signal('');
  protected readonly list = new ResourceState<SaleListItem[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.list.data()?.filter((s) =>
      !term || `${s.invoiceNo ?? ''} ${s.customerName} ${s.storeName} ${s.voucherNo ?? ''}`.toLowerCase().includes(term)) ?? null;
  });
  protected readonly owed = computed(() => (this.rows() ?? []).reduce((s, x) => s + (x.outstanding ?? 0), 0));
  protected readonly profit = computed(() => (this.rows() ?? []).reduce((s, x) => s + (x.profit ?? 0), 0));

  protected readonly rowId = ({ data }: { data: SaleListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.sales, LiveTopics.parties, LiveTopics.vouchers], () => this.list.refresh(this.query()));
  protected readonly columns: ColDef<SaleListItem>[] = [
    { headerName: 'Number', field: 'invoiceNo', minWidth: 140, maxWidth: 180, cellClass: 'bidi-ltr font-medium', valueFormatter: ({ value }) => value ?? 'Draft' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Customer', field: 'customerName', minWidth: 180 },
    {
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => {
        if (!data) return [];
        const s = saleStatus(data.status);
        const overdue = data.status === 'Posted' && (data.outstanding ?? 0) > 0 && data.dueDate !== null && data.dueDate < today();
        return [overdue ? { text: 'Overdue', variant: 'danger' } : { text: s.label, variant: s.variant }];
      },
    },
    { headerName: 'Store', field: 'storeName', minWidth: 130 },
    { headerName: 'Total', field: 'total', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums', valueFormatter: amount },
    {
      headerName: 'Profit', field: 'profit', type: 'rightAligned', minWidth: 110, valueFormatter: amount,
      cellClass: ({ value }) => `text-end bidi-ltr tabular-nums${(value ?? 0) < 0 ? ' text-destructive' : ''}`,
    },
    {
      headerName: 'To receive', field: 'outstanding', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: (p) => (p.data && !p.data.customerPartyId ? '—' : amount(p)),   // a walk-in pays on the spot
    },
    { headerName: 'Due', field: 'dueDate', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
  ];

  constructor() {
    effect(() => {
      this.status();
      untracked(() => void this.reload());
    });
  }

  protected reload(): Promise<void> {
    return this.list.load(this.query());
  }

  protected open(s: SaleListItem): void {
    void this.router.navigate(['/app/sales/invoices', s.id]);
  }

  private query() {
    return this.api.invoices({ status: this.status() });
  }
}
