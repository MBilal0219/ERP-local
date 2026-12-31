import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { PurchaseOrderListItem, PurchaseOrderStatus, PurchasingApi } from '../../data-access/purchasing.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** How far an order has come: closed, fully received, part received, or waiting (late when past its expected date). */
export function orderProgress(o: { status: PurchaseOrderStatus; received: number; expectedDate: string | null }): { text: string; variant: 'neutral' | 'success' | 'warning' | 'danger' } {
  if (o.received >= 1) return { text: 'Received', variant: 'success' };
  if (o.status === 'Closed') return { text: o.received > 0 ? `Closed · ${Math.round(o.received * 100)}% received` : 'Closed', variant: 'neutral' };
  if (o.expectedDate && o.expectedDate < today()) return { text: o.received > 0 ? `Late · ${Math.round(o.received * 100)}% received` : 'Late', variant: 'danger' };
  return o.received > 0 ? { text: `${Math.round(o.received * 100)}% received`, variant: 'warning' } : { text: 'Waiting', variant: 'neutral' };
}

/** /app/purchasing/orders — what was ordered from vendors and how much of it has come in. */
@Component({
  selector: 'app-orders-list-page',
  imports: [ShortcutKey, SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Purchase orders" description="What you asked vendors for. Receive the goods on a GRN; what is still to come shows here.">
      <app-live-pulse [at]="updatedAt()" />
      <a appShortcut="alt+n" hlmBtn routerLink="/app/purchasing/orders/new" *hasPermission="Permissions.Purchases.Manage">New purchase order</a>
    </app-page-header>
    <app-data-grid [prefetch]="prefetch" [search]="false" [rows]="rows()" [columns]="columns" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId" [context]="gridContext"
      emptyTitle="No purchase orders yet" emptyDescription="Order from a vendor when you want to track what is still to come. A shop that buys over the counter can skip orders and enter a purchase."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search vendor, number…" aria-label="Search purchase orders"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="orders-status" class="w-full sm:w-44" aria-label="Status" [value]="status() ?? ''" (valueChange)="status.set($any($event) || null)">
          <app-option value="">All orders</app-option>
          <app-option value="Open">Open</app-option>
          <app-option value="Closed">Closed</app-option>
        </app-select>
      </div>
      <span gridSummary>Waiting <b class="text-foreground">{{ waiting() }}</b></span>
    </app-data-grid>
  `,
})
export class OrdersListPage {
  private readonly api = inject(PurchasingApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly canManage = inject(PermissionService).can(Permissions.Purchases.Manage);
  protected readonly Permissions = Permissions;
  protected readonly status = signal<PurchaseOrderStatus | null>('Open');
  protected readonly search = signal('');
  protected readonly list = new ResourceState<PurchaseOrderListItem[]>();
  protected readonly gridContext = { actionsFor: (x: PurchaseOrderListItem) => this.actionsFor(x) };

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.list.data()?.filter((o) => !term || `${o.orderNo} ${o.vendorName} ${o.storeName}`.toLowerCase().includes(term)) ?? null;
  });
  protected readonly waiting = computed(() => (this.rows() ?? []).filter((o) => o.status === 'Open' && o.received < 1).length);
  protected readonly rowId = ({ data }: { data: PurchaseOrderListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases, LiveTopics.parties], () => this.list.refresh(this.query()));

  protected readonly columns: ColDef<PurchaseOrderListItem>[] = [
    { headerName: 'Number', field: 'orderNo', minWidth: 130, maxWidth: 170, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Vendor', field: 'vendorName', minWidth: 180 },
    {
      headerName: 'Status', colId: 'status', minWidth: 150, maxWidth: 210, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? [orderProgress(data)] : []),
    },
    { headerName: 'Expected', field: 'expectedDate', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
    { headerName: 'Deliver to', field: 'storeName', minWidth: 130 },
    {
      headerName: 'Total', field: 'total', type: 'rightAligned', minWidth: 130, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => formatMoney(value, '', false),
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  /** Resting on a row reads its document into the cache: the click opens it at once. */
  protected readonly prefetch = (row: { id: string }) => this.api.order(row.id);

  constructor() {
    effect(() => {
      this.status();
      untracked(() => void this.reload());
    });
  }

  protected reload(): Promise<void> {
    return this.list.load(this.query());
  }

  protected open(o: PurchaseOrderListItem): void {
    void this.router.navigate(['/app/purchasing/orders', o.id]);
  }

  private actionsFor(o: PurchaseOrderListItem): RowAction[] {
    const actions: RowAction[] = [{ label: 'View', run: () => this.open(o) }];
    if (!this.canManage()) return actions;
    if (o.status === 'Open' && o.received < 1)
      actions.push({ label: 'Receive goods', run: () => void this.router.navigate(['/app/purchasing/grns/new'], { queryParams: { order: o.id } }) });
    if (o.received === 0) actions.push({ label: 'Edit', run: () => void this.router.navigate(['/app/purchasing/orders', o.id, 'edit']) });
    actions.push({ label: o.status === 'Open' ? 'Close' : 'Open again', run: () => void this.setClosed(o, o.status === 'Open') });
    if (o.received === 0) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(o) });
    return actions;
  }

  private async setClosed(o: PurchaseOrderListItem, closed: boolean): Promise<void> {
    try {
      await firstValueFrom(this.api.setOrderClosed(o.id, closed));
      toast.success(`${o.orderNo} ${closed ? 'closed' : 'open again'}`);
      void this.reload();
    } catch (error) {
      toastError(error);
    }
  }

  private async remove(o: PurchaseOrderListItem): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({ what: o.orderNo, request: () => this.list.optimistic((rows) => rows.filter((r) => r.id !== o.id), this.api.removeOrder(o.id)), success: `${o.orderNo} deleted` });
  }

  private query() {
    return this.api.orders({ status: this.status() });
  }
}
