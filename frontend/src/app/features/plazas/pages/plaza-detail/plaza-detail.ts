import { ChangeDetectionStrategy, Component, computed, effect, inject, input } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from 'ag-grid-community';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PlazasApi } from '../../data-access/plazas.api';
import { Plaza, Unit, unitStatusBadge } from '../../data-access/plazas.models';

/** Plaza screen: its numbers and the list of shops / units with edit and delete. */
@Component({
  selector: 'app-plaza-detail-page',
  imports: [RouterLink, HlmButtonImports, HlmSkeletonImports, HasPermissionDirective, DataGrid, EmptyState, PageHeader, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './plaza-detail.html',
})
export class PlazaDetailPage {
  private readonly api = inject(PlazasApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly canManage = inject(PermissionService).can(Permissions.Plazas.Manage);

  readonly id = input.required<string>();

  protected readonly Permissions = Permissions;
  protected readonly plaza = new ResourceState<Plaza>();
  protected readonly units = new ResourceState<Unit[]>();
  protected readonly rent = computed(() => formatMoney(this.plaza.data()?.monthlyRent));
  protected readonly where = computed(() => [this.plaza.data()?.address, this.plaza.data()?.city].filter(Boolean).join(', ') || null);
  protected readonly rowId = ({ data }: { data: Unit }) => data.id;
  protected readonly gridContext = { actionsFor: (u: Unit) => this.actionsFor(u) };
  protected readonly columns: ColDef<Unit>[] = [
    { headerName: 'Shop no.', field: 'unitNo', maxWidth: 130 },
    { headerName: 'Floor', colId: 'floor', maxWidth: 130, valueGetter: ({ data }) => data?.floor ?? '—' },
    { headerName: 'Type', field: 'type', maxWidth: 130 },
    { headerName: 'Status', colId: 'status', maxWidth: 150, cellRenderer: BadgeCell, valueGetter: ({ data }) => data && unitStatusBadge(data.status) },
    { headerName: 'Area (sq ft)', colId: 'area', maxWidth: 140, type: 'numericColumn', valueGetter: ({ data }) => data?.areaSqFt ?? '—' },
    { headerName: 'Monthly rent', colId: 'rent', minWidth: 150, type: 'numericColumn', cellClass: 'tabular-nums', valueGetter: ({ data }) => formatMoney(data?.monthlyRent) },
    { headerName: 'Occupant', colId: 'occupant', minWidth: 180, valueGetter: ({ data }) => data?.occupantName ?? '—' },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, resizable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    effect(() => void this.reload());
  }

  protected async reload(): Promise<void> {
    const id = this.id();
    await Promise.all([this.plaza.load(this.api.plaza(id)), this.units.load(this.api.units(id))]);
  }

  protected edit(unit: Unit): void {
    if (this.canManage()) void this.router.navigate(['/app/plazas', this.id(), 'shops', unit.id]);
  }

  protected async removePlaza(plaza: Plaza): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `plaza "${plaza.name}"`,
      description: 'A plaza that still has shops cannot be deleted — delete its shops first.',
      request: () => this.api.deletePlaza(plaza.id),
      success: `${plaza.name} deleted`,
    });
    if (deleted) await this.router.navigate(['/app/plazas']);
  }

  private actionsFor(unit: Unit): RowAction[] {
    if (!this.canManage()) return [];
    return [
      { label: 'Edit', run: () => this.edit(unit) },
      { label: 'Delete', destructive: true, run: () => void this.removeUnit(unit) },
    ];
  }

  private async removeUnit(unit: Unit): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `shop "${unit.unitNo}"`,
      description: 'The shop is removed from this plaza.',
      request: () => this.api.deleteUnit(unit.id),
      success: `Shop ${unit.unitNo} deleted`,
    });
    if (deleted) void this.reload();
  }
}
