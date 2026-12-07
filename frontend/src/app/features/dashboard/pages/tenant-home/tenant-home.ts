import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDownLeft, lucideArrowUpRight, lucideFilePlus2, lucideUserPlus } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AccountsOverview } from '../../components/accounts-overview/accounts-overview';
import { ErpModules } from '../../components/erp-modules/erp-modules';
import { TeamOverview } from '../../components/team-overview/team-overview';

/**
 * Tenant dashboard. Each part shows only with its permission:
 *   header — who, which company, today, and the everyday actions (receipt, payment, voucher, party)
 *   money  — AccountsOverview (cash, parties, profit, trend, what needs attention)
 *   team   — TeamOverview (users, roles, activity) for admins
 *   modules — what is switched on
 * Sales, purchasing, stock and production join as their modules are built (docs/erp-modules/15-reports.md).
 */
@Component({
  selector: 'app-tenant-home-page',
  imports: [
    RouterLink, NgIcon, HlmButtonImports, HlmCardImports, AccountsOverview, ErpModules, LivePulse, PageHeader, StatusBadge, TeamOverview,
  ],
  providers: [provideIcons({ lucideArrowDownLeft, lucideArrowUpRight, lucideFilePlus2, lucideUserPlus })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-home.html',
  host: { class: 'flex flex-col gap-6' },
})
export class TenantHomePage {
  private readonly permissions = inject(PermissionService);

  protected readonly me = inject(AuthStore).me;
  protected readonly canAccounts = this.permissions.can(Permissions.AccountReports.View);
  protected readonly canPost = this.permissions.can(Permissions.Vouchers.Create);
  protected readonly canParties = this.permissions.can(Permissions.Parties.Manage);
  private readonly canUsers = this.permissions.can(Permissions.Users.View);
  private readonly canRoles = this.permissions.can(Permissions.Roles.View);
  private readonly canAudit = this.permissions.can(Permissions.Audit.View);
  protected readonly canTeam = computed(() => this.canUsers() || this.canRoles() || this.canAudit());
  protected readonly updatedAt = liveRefresh([LiveTopics.anyChange], () => Promise.resolve());

  protected readonly greeting = computed(() => {
    const hour = new Date().getHours();
    return hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening';
  });
  protected readonly today = new Date().toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
}
