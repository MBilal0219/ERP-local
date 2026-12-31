import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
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
import { formatQty } from '../../../products/data-access/units.api';
import { PRODUCTION_STATUSES, ProductionApi, ProductionListItem, productionStatus, ProductionStatus } from '../../data-access/production.api';

/** /app/production/orders — every production order: planned, on the floor, finished at their cost per piece, cancelled. */
@Component({
  selector: 'app-production-orders-page',
  imports: [SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Production orders" description="Plan what to make, issue the material, then receive the finished goods at their real cost.">
      <app-live-pulse [at]="updatedAt()" />
      <a hlmBtn routerLink="/app/production/orders/new" *hasPermission="Permissions.Production.Manage" data-testid="production-new">Start production</a>
    </app-page-header>
    <app-data-grid [prefetch]="prefetch" [search]="false" [rows]="rows()" [columns]="columns" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId" [context]="gridContext"
      emptyTitle="No production orders yet"
      emptyDescription="Start one for a product that has a BOM: the order shows the material it needs and what is in stock, then takes you through issue and finish."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search number, product, store…" aria-label="Search production orders"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="production-status" class="w-full sm:w-44" aria-label="Status" [value]="status() ?? ''" (valueChange)="status.set($any($event) || null)">
          <app-option value="">All statuses</app-option>
          @for (x of statuses; track x.value) {
            <app-option [value]="x.value">{{ x.label }}</app-option>
          }
        </app-select>
      </div>
    </app-data-grid>
  `,
})
export class ProductionOrdersPage {
  private readonly api = inject(ProductionApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);
  private readonly canManage = this.permissions.can(Permissions.Production.Manage);
  private readonly canPost = this.permissions.can(Permissions.Production.Post);
  protected readonly gridContext = { actionsFor: (x: ProductionListItem) => this.actionsFor(x) };

  protected readonly Permissions = Permissions;
  protected readonly statuses = PRODUCTION_STATUSES;
  protected readonly status = signal<ProductionStatus | null>(null);
  protected readonly search = signal('');
  protected readonly list = new ResourceState<ProductionListItem[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.list.data()?.filter((o) =>
      !term || `${o.orderNo} ${o.productName} ${o.rawStoreName} ${o.finishedStoreName}`.toLowerCase().includes(term)) ?? null;
  });

  protected readonly rowId = ({ data }: { data: ProductionListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.production], () => this.list.refresh(this.query()));
  protected readonly columns: ColDef<ProductionListItem>[] = [
    { headerName: 'Number', field: 'orderNo', minWidth: 140, maxWidth: 180, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Product', field: 'productName', minWidth: 180 },
    {
      headerName: 'Status', colId: 'status', minWidth: 120, maxWidth: 150, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => {
        if (!data) return [];
        const s = productionStatus(data.status);
        return [{ text: s.label, variant: s.variant }];
      },
    },
    {
      headerName: 'Planned', field: 'plannedQty', type: 'rightAligned', minWidth: 110, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value, data }) => `${formatQty(value)} ${data?.baseUnitCode ?? ''}`,
    },
    {
      headerName: 'Good', field: 'goodQty', type: 'rightAligned', minWidth: 100, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value, data }) => (data?.status === 'Completed' ? formatQty(value) : '—'),
    },
    {
      headerName: 'Cost / piece', field: 'unitCost', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value, data }) => formatMoney(data?.status === 'Completed' ? value : data?.standardUnitCost ?? 0, '', false) + (data?.status === 'Completed' ? '' : ' est.'),
    },
    { headerName: 'From', field: 'rawStoreName', minWidth: 120 },
    { headerName: 'Into', field: 'finishedStoreName', minWidth: 120 },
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

  protected open(o: ProductionListItem): void {
    void this.router.navigate(['/app/production/orders', o.id]);
  }

  /** A planned order is changed or deleted; once material is issued it is cancelled on its page (stock and vouchers go back). */
  private actionsFor(x: ProductionListItem): RowAction[] {
    const actions: RowAction[] = [{ label: 'View', run: () => this.open(x) }];
    if (x.status === 'Planned' && this.canManage()) {
      actions.push({ label: 'Edit', run: () => void this.router.navigate(['/app/production/orders', x.id, 'edit']) });
      actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(x) });
    }
    if ((x.status === 'InProgress' || x.status === 'Completed') && this.canPost()) {
      actions.push({ label: 'Cancel…', destructive: true, run: () => void this.router.navigate(['/app/production/orders', x.id], { fragment: 'cancel' }) });
    }
    return actions;
  }

  private async remove(x: ProductionListItem): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `production order ${x.orderNo}`,
      request: () => this.list.optimistic((rows) => rows.filter((r) => r.id !== x.id), this.api.remove(x.id)),
      success: 'Production order deleted',
    });
  }

  private query() {
    return this.api.orders(this.status());
  }
}
