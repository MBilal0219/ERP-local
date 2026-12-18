import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ChangedElsewhere } from '../../../../shared/components/changed-elsewhere/changed-elsewhere';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { UserBranchesCard } from '../../../company/branches/components/user-branches-card/user-branches-card';
import { RoleChecklist } from '../../components/role-checklist/role-checklist';
import { UserSidebarCard } from '../../../menu-design/components/user-sidebar-card/user-sidebar-card';
import { UserAccessCard } from '../../components/user-access-card/user-access-card';
import { SettingsApi } from '../../data-access/settings.api';
import { Role, UserRow } from '../../data-access/settings.models';
import { USER_STATUS } from '../users-list/users-columns';

/**
 * /app/settings/users/:id — change a user's roles or remove them from the organization (owner is read-only).
 * Live: a change to this user or the roles list reloads quietly; with unsaved edits it only shows a notice.
 */
@Component({
  selector: 'app-user-edit-page',
  imports: [HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, ChangedElsewhere, FormErrorAlert, LivePulse, PageHeader, StatusBadge, RoleChecklist, UserBranchesCard, UserAccessCard, UserSidebarCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-edit.html',
})
export class UserEditPage {
  private readonly api = inject(SettingsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly me = inject(AuthStore).me;

  protected readonly canBranches = inject(PermissionService).can(Permissions.Branches.View);
  protected readonly canAccess = inject(PermissionService).can(Permissions.Roles.View);

  readonly id = input.required<string>();

  protected readonly user = signal<UserRow | null>(null);
  protected readonly roles = signal<Role[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  /** Role ids as loaded; a different selection = unsaved edits. */
  private readonly saved = signal<ReadonlySet<string>>(new Set());
  private readonly dirty = computed(() => !sameSet(this.selected(), this.saved()));
  protected readonly stale = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly status = computed(() => USER_STATUS[this.user()?.status ?? 'Active']);
  protected readonly canRemove = computed(() => !!this.user() && !this.user()!.isOwner && this.user()!.id !== this.me()?.user.id);

  protected readonly updatedAt = liveRefresh([LiveTopics.users, LiveTopics.roles], () => this.remoteChange(), {
    when: (e) => e.topic === LiveTopics.roles || touches(this.id)(e),
  });

  constructor() {
    effect(() => void this.load(this.id()));
  }

  protected reloadLatest(): Promise<void> {
    return this.load(this.id());
  }

  private async remoteChange(): Promise<void> {
    if (this.pending()) return;   // our own save: we are leaving the page
    if (this.dirty()) this.stale.set(true);
    else await this.load(this.id());
  }

  protected async save(): Promise<void> {
    const user = this.user();
    if (!user) return;
    this.pending.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.setRoles(user.id, [...this.selected()]));
      toast.success(`Roles updated for ${user.fullName}`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(): Promise<void> {
    const user = this.user();
    if (!user) return;
    const deleted = await this.confirm.remove({
      what: `user "${user.fullName}"`,
      description: 'They are signed out and removed from this organization with all their roles. You can invite them again later.',
      request: () => this.api.removeUser(user.id),
      success: `${user.fullName} removed`,
    });
    if (deleted) await this.back();
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/settings/users']);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    this.stale.set(false);
    try {
      const [user, roles] = await Promise.all([firstValueFrom(this.api.user(id)), firstValueFrom(this.api.roles())]);
      this.roles.set(roles);
      this.selected.set(new Set(user.roles.map((r) => r.id)));
      this.saved.set(this.selected());
      this.user.set(user);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }
}

const sameSet = (a: ReadonlySet<string>, b: ReadonlySet<string>) => a.size === b.size && [...a].every((x) => b.has(x));
