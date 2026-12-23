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
import { PURCHASE_STATUSES, PurchaseListItem, purchaseStatus, PurchaseStatus, PurchasingApi } from '../../data-access/purchasing.api';

/** /app/purchasing/purchases — every purchase: drafts to finish, posted bills with what is still owed, cancelled ones. */
@Component({
  selector: 'app-purchases-list-page',
  imports: [SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, MoneyPipe, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Purchases" description="Goods bought from vendors, received into stock, and what is still owed on each bill.">
      <app-live-pulse [at]="updatedAt()" />
      <a hlmBtn routerLink="/app/purchasing/purchases/new" *hasPermission="Permissions.Purchases.Manage">New purchase</a>
    </app-page-header>
    <app-data-grid [search]="false" [rows]="rows()" [columns]="columns" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId"
      emptyTitle="No purchases yet" emptyDescription="Enter what you bought: it goes into stock as a batch at its cost, and the vendor's account shows what you owe."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search vendor, number, bill…" aria-label="Search purchases"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="purchases-status" class="w-full sm:w-44" aria-label="Status" [value]="status() ?? ''" (valueChange)="status.set($any($event) || null)">
          <app-option value="">All statuses</app-option>
          @for (x of statuses; track x.value) {
            <app-option [value]="x.value">{{ x.label }}</app-option>
          }
        </app-select>
        <span class="text-muted-foreground flex h-9 items-center text-sm tabular-nums" aria-live="polite">
          <span>Owed on these <b class="text-foreground">{{ owed() | money }}</b></span>
        </span>
      </div>
    </app-data-grid>
  `,
})
export class PurchasesListPage {
  private readonly api = inject(PurchasingApi);
  private readonly router = inject(Router);

  protected readonly Permissions = Permissions;
  protected readonly statuses = PURCHASE_STATUSES;
  protected readonly status = signal<PurchaseStatus | null>(null);
  protected readonly search = signal('');
  protected readonly list = new ResourceState<PurchaseListItem[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.list.data()?.filter((p) =>
      !term || `${p.purchaseNo ?? ''} ${p.vendorName} ${p.vendorBillNo ?? ''} ${p.storeName} ${p.voucherNo ?? ''}`.toLowerCase().includes(term)) ?? null;
  });
  protected readonly owed = computed(() => (this.rows() ?? []).reduce((s, p) => s + (p.outstanding ?? 0), 0));

  protected readonly rowId = ({ data }: { data: PurchaseListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases, LiveTopics.parties, LiveTopics.vouchers], () => this.list.refresh(this.query()));
  protected readonly columns: ColDef<PurchaseListItem>[] = [
    { headerName: 'Number', field: 'purchaseNo', minWidth: 140, maxWidth: 180, cellClass: 'bidi-ltr font-medium', valueFormatter: ({ value }) => value ?? 'Draft' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Vendor', field: 'vendorName', minWidth: 180 },
    { headerName: 'Bill no', field: 'vendorBillNo', minWidth: 100, maxWidth: 150, cellClass: 'bidi-ltr', valueFormatter: ({ value }) => value ?? '—' },
    {
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => {
        if (!data) return [];
        const s = purchaseStatus(data.status);
        const overdue = data.status === 'Posted' && (data.outstanding ?? 0) > 0 && data.dueDate !== null && data.dueDate < today();
        return [overdue ? { text: 'Overdue', variant: 'danger' } : { text: s.label, variant: s.variant }];
      },
    },
    { headerName: 'Store', field: 'storeName', minWidth: 130 },
    {
      headerName: 'Total', field: 'total', type: 'rightAligned', minWidth: 130, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => formatMoney(value, '', false),
    },
    {
      headerName: 'Owed', field: 'outstanding', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => (value === null || value === undefined ? '—' : formatMoney(value, '', false)),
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

  protected open(p: PurchaseListItem): void {
    void this.router.navigate(['/app/purchasing/purchases', p.id]);
  }

  private query() {
    return this.api.purchases({ status: this.status() });
  }
}
