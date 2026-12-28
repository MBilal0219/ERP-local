import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PlatformApi } from '../../data-access/platform.api';
import { TenantRow } from '../../data-access/platform.models';
import { tenantStatusBadge } from '../../data-access/tenant-status';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** EAS Platform → Tenants (M01 §7): list, open detail, edit, delete. Create/edit happen on their own pages. */
@Component({
  selector: 'app-tenants-list-page',
  imports: [ShortcutKey, LivePulse, RouterLink, HlmButtonImports, DataGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenants-list.html',
})
export class TenantsListPage implements OnInit {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  protected readonly tenants = new ResourceState<TenantRow[]>();
  protected readonly updatedAt = liveRefresh([LiveTopics.tenants], () =>
    this.tenants.refresh(this.api.tenants('', 1, 500).pipe(map((r) => r.items))));
  protected readonly rowId = ({ data }: { data: TenantRow }) => data.id;
  protected readonly gridContext = { actionsFor: (t: TenantRow) => this.actionsFor(t) };
  protected readonly columns: ColDef<TenantRow>[] = [
    { headerName: 'Tenant', field: 'name', minWidth: 180 },
    { headerName: 'Organization', colId: 'organization', minWidth: 180, valueGetter: ({ data }) => data?.organizationName ?? '—' },
    { headerName: 'Code', field: 'code', maxWidth: 180 },
    { headerName: 'Status', colId: 'status', maxWidth: 150, cellRenderer: BadgeCell, valueGetter: ({ data }) => data && tenantStatusBadge(data.status) },
    { headerName: 'Owner', field: 'ownerEmail', minWidth: 200 },
    { headerName: 'Users', field: 'activeUsers', maxWidth: 100, type: 'numericColumn' },
    { headerName: 'Invited', field: 'invitedUsers', maxWidth: 100, type: 'numericColumn' },
    { headerName: 'Support until', colId: 'support', maxWidth: 160, cellClass: 'bidi-ltr', valueGetter: ({ data }) => formatAppDate(data?.supportExpiresOn) },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.tenants.load(this.api.tenants('', 1, 500).pipe(map((r) => r.items)));
  }

  protected open(tenant: TenantRow): void {
    void this.router.navigate(['/platform/tenants', tenant.id]);
  }

  private actionsFor(tenant: TenantRow): RowAction[] {
    return [
      { label: 'Open', run: () => this.open(tenant) },
      { label: 'Edit', run: () => void this.router.navigate(['/platform/tenants', tenant.id, 'edit']) },
      { label: 'Delete', destructive: true, run: () => void this.remove(tenant) },
    ];
  }

  private async remove(tenant: TenantRow): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `tenant "${tenant.name}"`,
      description: 'Every member loses access immediately and the tenant leaves all lists. Its code can be used again.',
      request: () => this.api.deleteTenant(tenant.id),
      success: `${tenant.name} deleted`,
    });
    if (deleted) void this.reload();
  }
}
