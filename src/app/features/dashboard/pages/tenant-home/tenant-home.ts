import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ActivityList, ActivityRow } from '../../../../shared/components/activity-list/activity-list';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { PlazasApi } from '../../../plazas/data-access/plazas.api';
import { PropertySummary } from '../../../plazas/data-access/plazas.models';
import { SettingsApi } from '../../../settings/data-access/settings.api';

interface Stats {
  activeUsers: number;
  invited: number;
  roles: number;
  customRoles: number;
  auditTotal: number;
}

/**
 * Tenant dashboard: KPI cards + recent activity, each shown only when the session has the permission.
 * Updates live: any `*.changed` event (incl. dashboard.changed) re-fetches the tiles quietly, with an "updated" pulse.
 * Property / deals / money widgets join here with the Phase 2 modules.
 */
@Component({
  selector: 'app-tenant-home-page',
  imports: [HlmCardImports, ActivityList, LivePulse, PageHeader, StatCard, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-home.html',
})
export class TenantHomePage implements OnInit {
  private readonly api = inject(SettingsApi);
  private readonly plazasApi = inject(PlazasApi);
  private readonly permissions = inject(PermissionService);

  protected readonly me = inject(AuthStore).me;
  protected readonly canUsers = this.permissions.can(Permissions.Users.View);
  protected readonly canRoles = this.permissions.can(Permissions.Roles.View);
  protected readonly canAudit = this.permissions.can(Permissions.Audit.View);
  protected readonly canPlazas = this.permissions.can(Permissions.Plazas.View);
  protected readonly hasAny = computed(() => this.canUsers() || this.canRoles() || this.canAudit() || this.canPlazas());
  protected readonly property = signal<PropertySummary | null>(null);
  protected readonly rent = computed(() => formatMoney(this.property()?.monthlyRent));

  protected readonly loading = signal(true);
  protected readonly stats = signal<Partial<Stats>>({});
  protected readonly activity = signal<ActivityRow[] | null>(null);
  protected readonly updatedAt = liveRefresh([LiveTopics.anyChange], () => this.loadAll());

  async ngOnInit(): Promise<void> {
    await this.loadAll();
    this.loading.set(false);
  }

  private loadAll(): Promise<unknown> {
    return Promise.all([this.loadUsers(), this.loadRoles(), this.loadAudit(), this.loadProperty()]);
  }

  private async loadProperty(): Promise<void> {
    if (this.canPlazas()) this.property.set(await firstValueFrom(this.plazasApi.summary()).catch(() => null));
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
    this.stats.update((s) => ({ ...s, auditTotal: page?.total }));
    this.activity.set(
      (page?.items ?? []).map((a) => ({ id: a.id, at: a.at, action: a.action, who: a.userName ?? a.userEmail ?? 'System' })),
    );
  }
}
