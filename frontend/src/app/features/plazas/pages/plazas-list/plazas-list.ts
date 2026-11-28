import { ChangeDetectionStrategy, Component, computed, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from 'ag-grid-community';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PlazasApi } from '../../data-access/plazas.api';
import { Plaza } from '../../data-access/plazas.models';

/** Plazas (M04): the tenant's buildings with their shop counts. Create/edit on pages; delete with confirmation. */
@Component({
  selector: 'app-plazas-list-page',
  imports: [RouterLink, HlmButtonImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './plazas-list.html',
})
export class PlazasListPage implements OnInit {
  private readonly api = inject(PlazasApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly canManage = inject(PermissionService).can(Permissions.Plazas.Manage);

  protected readonly Permissions = Permissions;
  protected readonly plazas = new ResourceState<Plaza[]>();
  protected readonly totals = computed(() => {
    const list = this.plazas.data() ?? [];
    const sum = (pick: (p: Plaza) => number) => list.reduce((total, p) => total + pick(p), 0);
    return { plazas: list.length, units: sum((p) => p.units), available: sum((p) => p.available), rent: formatMoney(sum((p) => p.monthlyRent)) };
  });
  protected readonly rowId = ({ data }: { data: Plaza }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.plazas], () => this.plazas.refresh(this.api.plazas()));
  protected readonly gridContext = { actionsFor: (p: Plaza) => this.actionsFor(p) };
  protected readonly columns: ColDef<Plaza>[] = [
    { headerName: 'Plaza', field: 'name', minWidth: 200 },
    { headerName: 'City', colId: 'city', maxWidth: 160, valueGetter: ({ data }) => data?.city ?? '—' },
    { headerName: 'Floors', colId: 'floors', maxWidth: 100, type: 'numericColumn', valueGetter: ({ data }) => data?.floors ?? '—' },
    { headerName: 'Shops', field: 'units', maxWidth: 100, type: 'numericColumn' },
    { headerName: 'Available', field: 'available', maxWidth: 120, type: 'numericColumn' },
    { headerName: 'Rented', field: 'rented', maxWidth: 110, type: 'numericColumn' },
    { headerName: 'Sold', field: 'sold', maxWidth: 100, type: 'numericColumn' },
    { headerName: 'Monthly rent', colId: 'rent', minWidth: 160, type: 'numericColumn', cellClass: 'tabular-nums', valueGetter: ({ data }) => formatMoney(data?.monthlyRent) },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, resizable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.plazas.load(this.api.plazas());
  }

  protected open(plaza: Plaza): void {
    void this.router.navigate(['/app/plazas', plaza.id]);
  }

  private actionsFor(plaza: Plaza): RowAction[] {
    const actions: RowAction[] = [{ label: 'Open', run: () => this.open(plaza) }];
    if (!this.canManage()) return actions;
    actions.push({ label: 'Edit', run: () => void this.router.navigate(['/app/plazas', plaza.id, 'edit']) });
    actions.push({ label: 'Add shop', run: () => void this.router.navigate(['/app/plazas', plaza.id, 'shops', 'new']) });
    actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(plaza) });
    return actions;
  }

  private async remove(plaza: Plaza): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `plaza "${plaza.name}"`,
      description: 'A plaza that still has shops cannot be deleted — delete its shops first.',
      request: () => this.api.deletePlaza(plaza.id),
      success: `${plaza.name} deleted`,
    });
    if (deleted) void this.reload();
  }
}
