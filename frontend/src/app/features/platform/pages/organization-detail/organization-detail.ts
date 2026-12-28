import { ChangeDetectionStrategy, Component, computed, effect, inject, input } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { OrganizationFacts } from '../../components/organization-facts/organization-facts';
import { PlatformApi } from '../../data-access/platform.api';
import { OrganizationDetails, OrganizationTenant } from '../../data-access/platform.models';
import { tenantStatusBadge } from '../../data-access/tenant-status';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** Organization screen: company + contact details and the tenants it owns. Edit / delete from here. */
@Component({
  selector: 'app-organization-detail-page',
  imports: [ShortcutKey, LivePulse, RouterLink, HlmButtonImports, HlmSkeletonImports, DataGrid, EmptyState, PageHeader, OrganizationFacts],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './organization-detail.html',
})
export class OrganizationDetailPage {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  readonly id = input.required<string>();

  protected readonly organization = new ResourceState<OrganizationDetails>();
  protected readonly updatedAt = liveRefresh([LiveTopics.organizations], () => this.organization.refresh(this.api.organization(this.id())));
  protected readonly newTenantQuery = computed(() => ({ organizationId: this.id() }));
  protected readonly rowId = ({ data }: { data: OrganizationTenant }) => data.id;
  protected readonly tenantColumns: ColDef<OrganizationTenant>[] = [
    { headerName: 'Tenant', field: 'name', minWidth: 200 },
    { headerName: 'Code', field: 'code', maxWidth: 220 },
    { headerName: 'Status', colId: 'status', maxWidth: 160, cellRenderer: BadgeCell, valueGetter: ({ data }) => data && tenantStatusBadge(data.status) },
  ];

  constructor() {
    effect(() => void this.reload());
  }

  protected reload(): Promise<void> {
    return this.organization.load(this.api.organization(this.id()));
  }

  protected openTenant(tenant: OrganizationTenant): void {
    void this.router.navigate(['/platform/tenants', tenant.id]);
  }

  protected async remove(organization: OrganizationDetails): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `organization "${organization.name}"`,
      description: 'The organization is removed from every list. An organization that still has tenants cannot be deleted.',
      request: () => this.api.deleteOrganization(organization.id),
      success: `${organization.name} deleted`,
    });
    if (deleted) await this.router.navigate(['/platform/organizations']);
  }
}
