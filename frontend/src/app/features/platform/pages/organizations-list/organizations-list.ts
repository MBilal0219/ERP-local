import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PlatformApi } from '../../data-access/platform.api';
import { OrganizationRow } from '../../data-access/platform.models';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** EAS Platform → Organizations: customer companies. Create/edit on their own pages; delete with confirmation. */
@Component({
  selector: 'app-organizations-list-page',
  imports: [ShortcutKey, LivePulse, RouterLink, HlmButtonImports, DataGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './organizations-list.html',
})
export class OrganizationsListPage implements OnInit {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  protected readonly organizations = new ResourceState<OrganizationRow[]>();
  protected readonly updatedAt = liveRefresh([LiveTopics.organizations], () =>
    this.organizations.refresh(this.api.organizations().pipe(map((r) => r.items))));
  protected readonly rowId = ({ data }: { data: OrganizationRow }) => data.id;
  protected readonly gridContext = { actionsFor: (o: OrganizationRow) => this.actionsFor(o) };
  protected readonly columns: ColDef<OrganizationRow>[] = [
    { headerName: 'Organization', field: 'name', minWidth: 200 },
    { headerName: 'Contact', colId: 'contact', minWidth: 160, valueGetter: ({ data }) => data?.contactName ?? '—' },
    { headerName: 'Email', colId: 'email', minWidth: 200, valueGetter: ({ data }) => data?.email ?? '—' },
    { headerName: 'Phone', colId: 'phone', maxWidth: 170, cellClass: 'bidi-ltr', valueGetter: ({ data }) => data?.phone ?? '—' },
    { headerName: 'City', colId: 'city', maxWidth: 160, valueGetter: ({ data }) => data?.city ?? '—' },
    { headerName: 'Tenants', field: 'tenants', maxWidth: 110, type: 'numericColumn' },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.organizations.load(this.api.organizations().pipe(map((r) => r.items)));
  }

  protected open(organization: OrganizationRow): void {
    void this.router.navigate(['/platform/organizations', organization.id]);
  }

  private actionsFor(organization: OrganizationRow): RowAction[] {
    return [
      { label: 'Open', run: () => this.open(organization) },
      { label: 'Edit', run: () => void this.router.navigate(['/platform/organizations', organization.id, 'edit']) },
      { label: 'Delete', destructive: true, run: () => void this.remove(organization) },
    ];
  }

  private async remove(organization: OrganizationRow): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `organization "${organization.name}"`,
      description: 'The organization is removed from every list. An organization that still has tenants cannot be deleted.',
      request: () => this.api.deleteOrganization(organization.id),
      success: `${organization.name} deleted`,
    });
    if (deleted) void this.reload();
  }
}
