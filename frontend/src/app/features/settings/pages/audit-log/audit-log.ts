import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { allPages } from '../../../../shared/components/data-grid/list-export';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Pager } from '../../../../shared/components/pager/pager';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AuditFilters, AuditFilterValue } from '../../components/audit-filters/audit-filters';
import { SettingsApi } from '../../data-access/settings.api';
import { AuditRow, Paged, UserRow } from '../../data-access/settings.models';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';

const PAGE_SIZE = 50;

/** Settings → Audit log (M03 §8): newest first, filter by user / action / date, server-side paging. */
@Component({
  selector: 'app-audit-log-page',
  imports: [LivePulse, DataGrid, PageHeader, Pager, AuditFilters],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './audit-log.html',
})
export class AuditLogPage implements OnInit {
  private readonly api = inject(SettingsApi);

  protected readonly pageSize = PAGE_SIZE;
  protected readonly result = new ResourceState<Paged<AuditRow>>();
  protected readonly updatedAt = liveRefresh([LiveTopics.audit], () => this.reload(true));
  protected readonly rows = signal<AuditRow[] | null>(null);
  protected readonly users = signal<UserRow[]>([]);
  protected readonly filter = signal<AuditFilterValue>({ userId: null, action: null, from: null, to: null });
  protected readonly page = signal(1);
  protected readonly columns: ColDef<AuditRow>[] = [
    { headerName: 'When', colId: 'at', maxWidth: 180, sortable: false, cellClass: 'bidi-ltr', valueGetter: ({ data }) => formatAppDate(data?.at, true) },
    { headerName: 'User', colId: 'user', minWidth: 160, valueGetter: ({ data }) => data?.userName ?? data?.userEmail ?? 'System' },
    { headerName: 'Action', field: 'action', minWidth: 190 },
    { headerName: 'Entity', colId: 'entity', maxWidth: 160, valueGetter: ({ data }) => data?.entityType ?? '—' },
    { headerName: 'IP', field: 'ip', maxWidth: 150 },
    { headerName: 'Details', field: 'changesJson', minWidth: 260, tooltipField: 'changesJson' },
  ];

  ngOnInit(): void {
    void this.reload();
    void firstValueFrom(this.api.users()).then((r) => this.users.set(r.items), () => undefined);
  }

  protected apply(value: AuditFilterValue): void {
    this.filter.set(value);
    this.page.set(1);
    void this.reload();
  }

  protected goTo(page: number): void {
    this.page.set(page);
    void this.reload();
  }

  /** quiet = live refresh: keep the rows on screen and swap them when the new page arrives. */
  protected async reload(quiet = false): Promise<void> {
    await this.result[quiet ? 'refresh' : 'load'](this.request(this.page(), PAGE_SIZE));
    this.rows.set(this.result.data()?.items ?? (this.result.error() ? null : []));
  }

  /** Export: every entry of these filters, not only this page. */
  protected readonly allRows = () => allPages((page, pageSize) => this.request(page, pageSize));

  private request(page: number, pageSize: number) {
    const f = this.filter();
    return this.api.audit({
      userId: f.userId,
      action: f.action,
      from: f.from ? new Date(`${f.from}T00:00:00+05:00`).toISOString() : null,   // whole days in Asia/Karachi
      to: f.to ? new Date(new Date(`${f.to}T00:00:00+05:00`).getTime() + 86_400_000).toISOString() : null,
      page,
      pageSize,
    });
  }
}
