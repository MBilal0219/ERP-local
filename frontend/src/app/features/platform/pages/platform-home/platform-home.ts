import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ActivityList, ActivityRow } from '../../../../shared/components/activity-list/activity-list';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { PlatformApi } from '../../data-access/platform.api';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';

interface PlatformStats {
  tenants: number;
  active: number;
  suspended: number;
  users: number;
  supportExpiring: number;
}

const DAY = 86_400_000;

/** EAS Platform dashboard: tenant counts, users across tenants, AMC renewals due, recent platform activity. */
@Component({
  selector: 'app-platform-home-page',
  imports: [LivePulse, ActivityList, PageHeader, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-home.html',
})
export class PlatformHomePage implements OnInit {
  private readonly api = inject(PlatformApi);

  protected readonly loading = signal(true);
  protected readonly stats = signal<PlatformStats | null>(null);
  protected readonly activity = signal<ActivityRow[] | null>(null);
  protected readonly updatedAt = liveRefresh([LiveTopics.anyChange], () => this.load());

  async ngOnInit(): Promise<void> {
    await this.load();
    this.loading.set(false);
  }

  private async load(): Promise<void> {
    const [tenants, audit] = await Promise.all([
      firstValueFrom(this.api.tenants('', 1, 500)).catch(() => null),
      firstValueFrom(this.api.audit(1, 6)).catch(() => null),
    ]);
    const items = tenants?.items ?? [];
    const soon = Date.now() + 30 * DAY;
    this.stats.set({
      tenants: tenants?.total ?? 0,
      active: items.filter((t) => t.status === 'Active').length,
      suspended: items.filter((t) => t.status === 'Suspended').length,
      users: items.reduce((sum, t) => sum + t.activeUsers, 0),
      supportExpiring: items.filter((t) => t.supportExpiresOn && new Date(t.supportExpiresOn).getTime() <= soon).length,
    });
    this.activity.set(
      (audit?.items ?? []).map((a) => ({ id: a.id, at: a.at, action: a.action, who: a.userEmail ?? 'System', context: a.tenantName })),
    );
  }
}
