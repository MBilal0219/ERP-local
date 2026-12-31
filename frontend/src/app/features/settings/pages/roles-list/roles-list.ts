import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { SettingsApi } from '../../data-access/settings.api';
import { Role } from '../../data-access/settings.models';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** Settings → Roles: tenant roles with their permission count and users; open the editor or delete a custom role. */
@Component({
  selector: 'app-roles-list-page',
  imports: [ShortcutKey, RouterLink, HlmButtonImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './roles-list.html',
})
export class RolesListPage implements OnInit {
  private readonly api = inject(SettingsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly canManage = inject(PermissionService).can(Permissions.Roles.Manage);

  protected readonly Permissions = Permissions;
  protected readonly roles = new ResourceState<Role[]>();
  protected readonly rowId = ({ data }: { data: Role }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.roles], () => this.roles.refresh(this.api.roles()));
  protected readonly gridContext = { actionsFor: (r: Role) => this.actionsFor(r) };
  protected readonly columns: ColDef<Role>[] = [
    { headerName: 'Role', field: 'name', minWidth: 150 },
    { headerName: 'Description', field: 'description', minWidth: 240 },
    {
      headerName: 'Type',
      colId: 'type',
      maxWidth: 140,
      cellRenderer: BadgeCell,
      valueGetter: ({ data }) => (data?.isSystem ? { text: 'System', variant: 'info' } : { text: 'Custom', variant: 'neutral' }),
    },
    {
      headerName: 'Permissions',
      colId: 'permissions',
      maxWidth: 150,
      type: 'numericColumn',
      valueGetter: ({ data }) => (data?.isOwnerRole ? 'All' : data?.permissions.length),
    },
    { headerName: 'Users', field: 'userCount', maxWidth: 110, type: 'numericColumn' },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.roles.load(this.api.roles());
  }

  protected open(role: Role): void {
    void this.router.navigate(['/app/settings/roles', role.id]);
  }

  private actionsFor(role: Role): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() && !role.isOwnerRole ? 'Edit' : 'View', run: () => this.open(role) }];
    if (this.canManage() && !role.isSystem) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(role) });
    return actions;
  }

  private async remove(role: Role): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `role "${role.name}"`,
      description: 'A role that is still assigned to users cannot be deleted — reassign them first.',
      request: () => this.roles.optimistic((rows) => rows.filter((r) => r.id !== role.id), this.api.deleteRole(role.id)),
      success: `Role "${role.name}" deleted`,
    });
  }
}
