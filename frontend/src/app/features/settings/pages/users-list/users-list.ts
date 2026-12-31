import { ChangeDetectionStrategy, Component, computed, inject, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, map, Observable } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { SettingsApi } from '../../data-access/settings.api';
import { UserRow } from '../../data-access/settings.models';
import { userColumns } from './users-columns';
import { toastError } from '../../../../core/http/error-toast.interceptor';

/** Settings → Users (M03 §8): list; invite and edit roles on their own pages; deactivate/reactivate, resend invite, delete. */
@Component({
  selector: 'app-users-list-page',
  imports: [RouterLink, HlmButtonImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './users-list.html',
})
export class UsersListPage implements OnInit {
  private readonly api = inject(SettingsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly me = inject(AuthStore).me;
  private readonly canManage = inject(PermissionService).can(Permissions.Users.Manage);

  protected readonly Permissions = Permissions;
  protected readonly users = new ResourceState<UserRow[]>();
  protected readonly columns = computed(() => userColumns(this.canManage()));
  protected readonly gridContext = { actionsFor: (u: UserRow) => this.actionsFor(u) };
  protected readonly rowId = ({ data }: { data: UserRow }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.users], () => this.users.refresh(this.source()));

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.users.load(this.source());
  }

  private source(): Observable<UserRow[]> {
    return this.api.users().pipe(map((page) => page.items));
  }

  private actionsFor(user: UserRow): RowAction[] {
    if (!this.canManage() || user.isOwner) return [];
    const self = user.id === this.me()?.user.id;
    const actions: RowAction[] = [{ label: 'Edit roles and access', run: () => void this.router.navigate(['/app/settings/users', user.id]) }];
    if (user.status === 'Invited') actions.push({ label: 'Resend invitation', run: () => void this.act(this.api.resendInvite(user.id), 'Invitation sent again') });
    if (user.status === 'Deactivated') actions.push({ label: 'Reactivate', run: () => void this.act(this.api.reactivate(user.id), `${user.fullName} reactivated`) });
    else if (!self) actions.push({ label: 'Deactivate', run: () => void this.deactivate(user) });
    if (!self) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(user) });
    return actions;
  }

  private async deactivate(user: UserRow): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Deactivate ${user.fullName}?`,
      description: 'They are signed out immediately and cannot sign in to this organization until reactivated.',
      confirmLabel: 'Deactivate',
      destructive: true,
    });
    if (ok) await this.act(this.api.deactivate(user.id), `${user.fullName} deactivated`);
  }

  private async remove(user: UserRow): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `user "${user.fullName}"`,
      description: 'They are signed out and removed from this organization with all their roles. You can invite them again later.',
      request: () => this.users.optimistic((rows) => rows.filter((r) => r.id !== user.id), this.api.removeUser(user.id)),
      success: `${user.fullName} removed`,
    });
  }

  private async act(request: Observable<unknown>, success: string): Promise<void> {
    try {
      await firstValueFrom(request);
      toast.success(success);
      void this.reload();
    } catch (error) {
      toastError(error);
    }
  }
}
