import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ActivityList, ActivityRow } from '../../../../shared/components/activity-list/activity-list';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { SettingsApi } from '../../../settings/data-access/settings.api';

interface Stats {
  activeUsers: number;
  invited: number;
  roles: number;
  customRoles: number;
}

/** Team and access, for whoever manages users/roles/audit: people, invitations, roles, then the latest activity. */
@Component({
  selector: 'app-team-overview',
  imports: [ActivityList, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="grid grid-cols-[minmax(0,1fr)] gap-4 xl:grid-cols-3">
      <div class="grid grid-cols-[minmax(0,1fr)] content-start gap-4 sm:grid-cols-3 xl:grid-cols-1">
        @if (canUsers()) {
          <app-stat-card label="Active users" icon="lucideUsers" [value]="stats().activeUsers ?? null" [loading]="loading()"
            [hint]="(stats().invited ?? 0) + ' invited'" link="/app/settings/users" />
        }
        @if (canRoles()) {
          <app-stat-card label="Roles" icon="lucideShieldCheck" [value]="stats().roles ?? null" [loading]="loading()"
            [hint]="(stats().customRoles ?? 0) + ' custom'" link="/app/settings/roles" />
        }
      </div>
      @if (canAudit()) {
        <div class="xl:col-span-2"><app-activity-list [rows]="activity()" link="/app/settings/audit" /></div>
      }
    </div>
  `,
})
export class TeamOverview implements OnInit {
  private readonly api = inject(SettingsApi);
  private readonly permissions = inject(PermissionService);

  protected readonly canUsers = this.permissions.can(Permissions.Users.View);
  protected readonly canRoles = this.permissions.can(Permissions.Roles.View);
  protected readonly canAudit = this.permissions.can(Permissions.Audit.View);

  protected readonly loading = signal(true);
  protected readonly stats = signal<Partial<Stats>>({});
  protected readonly activity = signal<ActivityRow[] | null>(null);

  constructor() {
    liveRefresh([LiveTopics.anyChange], () => this.loadAll());
  }

  async ngOnInit(): Promise<void> {
    await this.loadAll();
    this.loading.set(false);
  }

  private loadAll(): Promise<unknown> {
    return Promise.all([this.loadUsers(), this.loadRoles(), this.loadAudit()]);
  }

  private async loadUsers(): Promise<void> {
    if (!this.canUsers()) return;
    const users = await firstValueFrom(this.api.users()).catch(() => null);
    if (!users) return;
    this.stats.update((s) => ({
      ...s,
      activeUsers: users.items.filter((u) => u.status === 'Active').length,
      invited: users.items.filter((u) => u.status === 'Invited').length,
    }));
  }

  private async loadRoles(): Promise<void> {
    if (!this.canRoles()) return;
    const roles = await firstValueFrom(this.api.roles()).catch(() => null);
    if (roles) this.stats.update((s) => ({ ...s, roles: roles.length, customRoles: roles.filter((r) => !r.isSystem).length }));
  }

  private async loadAudit(): Promise<void> {
    if (!this.canAudit()) return;
    const page = await firstValueFrom(this.api.audit({ page: 1, pageSize: 6 })).catch(() => null);
    this.activity.set(
      (page?.items ?? []).map((a) => ({ id: a.id, at: a.at, action: a.action, who: a.userName ?? a.userEmail ?? 'System' })),
    );
  }
}
