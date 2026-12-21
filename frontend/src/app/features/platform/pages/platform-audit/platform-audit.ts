import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Pager } from '../../../../shared/components/pager/pager';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { Paged } from '../../../settings/data-access/settings.models';
import { PlatformApi } from '../../data-access/platform.api';
import { PlatformAuditRow } from '../../data-access/platform.models';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';

const PAGE_SIZE = 50;

/** EAS Platform → audit: tenant lifecycle actions, platform sign-ins and tenant-less auth events. */
@Component({
  selector: 'app-platform-audit-page',
  imports: [LivePulse, DataGrid, PageHeader, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-audit.html',
})
export class PlatformAuditPage implements OnInit {
  private readonly api = inject(PlatformApi);

  protected readonly pageSize = PAGE_SIZE;
  protected readonly page = signal(1);
  protected readonly result = new ResourceState<Paged<PlatformAuditRow>>();
  protected readonly updatedAt = liveRefresh([LiveTopics.audit], () => this.reload(true));
  protected readonly columns: ColDef<PlatformAuditRow>[] = [
    { headerName: 'When', colId: 'at', maxWidth: 180, cellClass: 'bidi-ltr', valueGetter: ({ data }) => formatAppDate(data?.at, true) },
    { headerName: 'Action', field: 'action', minWidth: 200 },
    { headerName: 'Tenant', colId: 'tenant', minWidth: 160, valueGetter: ({ data }) => data?.tenantName ?? '—' },
    { headerName: 'By', colId: 'by', minWidth: 200, valueGetter: ({ data }) => data?.userEmail ?? '—' },
    { headerName: 'IP', field: 'ip', maxWidth: 150 },
    { headerName: 'Details', field: 'changesJson', minWidth: 240, tooltipField: 'changesJson' },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected goTo(page: number): void {
    this.page.set(page);
    void this.reload();
  }

  protected reload(quiet = false): Promise<void> {
    return this.result[quiet ? 'refresh' : 'load'](this.api.audit(this.page(), PAGE_SIZE));
  }
}
