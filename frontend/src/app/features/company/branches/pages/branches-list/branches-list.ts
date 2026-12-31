import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from '../../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { liveRefresh } from '../../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../../core/permissions/permission.service';
import { Permissions } from '../../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../../shared/util/resource-state';
import { Branch, BranchesApi } from '../../data-access/branches.api';

import { ShortcutKey } from '../../../../../core/shortcuts/shortcuts';
/** Settings → Branches. */
@Component({
  selector: 'app-branches-list-page',
  imports: [ShortcutKey, RouterLink, HlmButtonImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Branches" description="Every shop, factory or warehouse. Users see only the branches they are tied to.">
      <app-live-pulse [at]="updatedAt()" />
      <a appShortcut="alt+n" hlmBtn routerLink="/app/settings/branches/new" *hasPermission="Permissions.Branches.Manage">New branch</a>
    </app-page-header>
    <app-data-grid [rows]="branches.data()" [columns]="columns" [loading]="branches.loading()" [error]="branches.error()"
      [context]="gridContext" [rowId]="rowId" emptyTitle="No branches" (retry)="reload()" (rowClicked)="open($event)" />
  `,
})
export class BranchesListPage implements OnInit {
  private readonly api = inject(BranchesApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly canManage = inject(PermissionService).can(Permissions.Branches.Manage);

  protected readonly Permissions = Permissions;
  protected readonly branches = new ResourceState<Branch[]>();
  protected readonly rowId = ({ data }: { data: Branch }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.branches], () => this.branches.refresh(this.api.branches()));
  protected readonly gridContext = { actionsFor: (b: Branch) => this.actionsFor(b) };
  protected readonly columns: ColDef<Branch>[] = [
    { headerName: 'Code', field: 'code', maxWidth: 130 },
    { headerName: 'Branch', field: 'name', minWidth: 160 },
    { headerName: 'City', field: 'city' },
    { headerName: 'Phone', field: 'phone', cellClass: 'bidi-ltr' },
    {
      headerName: 'Status',
      colId: 'status',
      minWidth: 180,
      cellRenderer: BadgeCell,
      valueGetter: ({ data }) => [
        data?.isActive ? { text: 'Open', variant: 'success' } : { text: 'Closed', variant: 'neutral' },
        ...(data?.isHeadOffice ? [{ text: 'Head office', variant: 'info' }] : []),
      ],
    },
    { headerName: 'Users', field: 'users', maxWidth: 110, type: 'numericColumn' },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.branches.load(this.api.branches());
  }

  protected open(branch: Branch): void {
    if (this.canManage()) void this.router.navigate(['/app/settings/branches', branch.id]);
  }

  private actionsFor(branch: Branch): RowAction[] {
    if (!this.canManage()) return [];
    const actions: RowAction[] = [{ label: 'Edit', run: () => this.open(branch) }];
    if (!branch.isHeadOffice) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(branch) });
    return actions;
  }

  private async remove(branch: Branch): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `branch "${branch.name}"`,
      description: 'A branch with users or records cannot be deleted — close it instead.',
      request: () => this.branches.optimistic((rows) => rows.filter((r) => r.id !== branch.id), this.api.remove(branch.id)),
      success: `${branch.name} deleted`,
    });
  }
}
