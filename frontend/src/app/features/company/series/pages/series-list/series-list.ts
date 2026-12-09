import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from 'ag-grid-community';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { liveRefresh } from '../../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../../core/live/live.models';
import { ConfirmService } from '../../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../../shared/util/resource-state';
import { Series, SERIES_RESETS, SeriesApi, SeriesSetup } from '../../data-access/series.api';

/** Settings → Document numbering: every series of every document type (eas-accounts' Series Setup). */
@Component({
  selector: 'app-series-list-page',
  imports: [RouterLink, HlmButtonImports, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Document numbering"
      description="How each document is numbered. A branch's own series wins over the one for all branches.">
      <app-live-pulse [at]="updatedAt()" />
      <a hlmBtn routerLink="/app/settings/numbering/new">New series</a>
    </app-page-header>
    <app-data-grid [rows]="setup.data()?.series ?? null" [columns]="columns" [loading]="setup.loading()" [error]="setup.error()"
      [context]="gridContext" [rowId]="rowId" emptyTitle="No series" (retry)="reload()" (rowClicked)="open($event)" />
  `,
})
export class SeriesListPage implements OnInit {
  private readonly api = inject(SeriesApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  protected readonly setup = new ResourceState<SeriesSetup>();
  protected readonly rowId = ({ data }: { data: Series }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.series], () => this.setup.refresh(this.api.setup()));
  protected readonly gridContext = { actionsFor: (s: Series) => this.actionsFor(s) };
  protected readonly columns: ColDef<Series>[] = [
    { headerName: 'Document', field: 'documentName', minWidth: 200, valueGetter: ({ data }) => data && `${data.documentName} (${data.documentType})` },
    { headerName: 'Series', field: 'name', minWidth: 160 },
    { headerName: 'Branch', colId: 'branch', valueGetter: ({ data }) => data?.branchName ?? 'All branches' },
    { headerName: 'Next number', field: 'next', minWidth: 170, cellClass: 'bidi-ltr font-mono tabular-nums' },
    { headerName: 'Starts again', colId: 'reset', valueGetter: ({ data }) => SERIES_RESETS.find((r) => r.value === data?.reset)?.label },
    {
      headerName: 'Status',
      colId: 'status',
      minWidth: 160,
      cellRenderer: BadgeCell,
      valueGetter: ({ data }) => [
        data?.isActive ? { text: 'Active', variant: 'success' } : { text: 'Off', variant: 'neutral' },
        ...(data?.used ? [{ text: 'In use', variant: 'info' }] : []),
      ],
    },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, resizable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.setup.load(this.api.setup());
  }

  protected open(series: Series): void {
    void this.router.navigate(['/app/settings/numbering', series.id]);
  }

  private actionsFor(series: Series): RowAction[] {
    const actions: RowAction[] = [{ label: 'Edit', run: () => this.open(series) }];
    if (!series.used) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(series) });
    return actions;
  }

  private async remove(series: Series): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `series "${series.name}"`,
      description: 'Only a series that has not numbered any document can be deleted.',
      request: () => this.api.remove(series.id),
      success: `${series.name} deleted`,
    });
    if (deleted) void this.reload();
  }
}
