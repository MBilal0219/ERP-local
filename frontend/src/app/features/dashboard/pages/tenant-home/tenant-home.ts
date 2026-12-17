import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AccountsOverview } from '../../components/accounts-overview/accounts-overview';
import { BranchComparison } from '../../components/branch-comparison/branch-comparison';
import { DashboardToolbar } from '../../components/dashboard-toolbar/dashboard-toolbar';
import { ErpModules } from '../../components/erp-modules/erp-modules';
import { KeyNumbers } from '../../components/key-numbers/key-numbers';
import { InventoryOverview } from '../../components/inventory-overview/inventory-overview';
import { PurchasingOverview } from '../../components/purchasing-overview/purchasing-overview';
import { QuickActions } from '../../components/quick-actions/quick-actions';
import { TeamOverview } from '../../components/team-overview/team-overview';
import { DashboardStore } from '../../data-access/dashboard.store';
import { DashboardSection, dashboardPlan } from '../../util/dashboard-plan';
import { dayRange } from '../../util/dashboard.util';

/**
 * Tenant dashboard: one page composed per user (dashboardPlan) from the permissions their roles give and the branches
 * they work in. Owners and admins get the whole business, accountants the money, store keepers the stock, buyers
 * purchasing; branch users see their branches only (the server scopes every figure). Filters: period, branch, store
 * (DashboardToolbar). Actions: only those the user may do (QuickActions).
 * Production, sales and expenses join as their modules are built (docs/erp-modules/15-reports.md).
 */
@Component({
  selector: 'app-tenant-home-page',
  imports: [
    HlmCardImports, AccountsOverview, BranchComparison, DashboardToolbar, ErpModules, InventoryOverview, KeyNumbers, LivePulse, PageHeader, PurchasingOverview,
    QuickActions, StatusBadge, TeamOverview,
  ],
  providers: [DashboardStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-home.html',
  host: { class: 'flex flex-col gap-4' },
})
export class TenantHomePage {
  private readonly permissions = inject(PermissionService);
  protected readonly store = inject(DashboardStore);
  protected readonly me = inject(AuthStore).me;

  private readonly canUsers = this.permissions.can(Permissions.Users.View);
  private readonly canRoles = this.permissions.can(Permissions.Roles.View);
  private readonly canAudit = this.permissions.can(Permissions.Audit.View);

  protected readonly plan = computed(() => dashboardPlan({
    money: this.store.canMoney(),
    stock: this.store.canStock(),
    buying: this.store.canBuying(),
    team: this.canUsers() || this.canRoles() || this.canAudit(),
    manyBranches: this.store.allBranches(),
  }));

  protected readonly headings: Record<DashboardSection, string> = {
    money: 'Money', branches: 'Branches', inventory: 'Inventory', purchasing: 'Purchasing', team: 'Team & access',
  };

  protected readonly greeting = computed(() => {
    const hour = new Date().getHours();
    return hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening';
  });

  /** Company · whose view · where · when. */
  protected readonly subtitle = computed(() => {
    const p = this.store.period();
    const branch = this.store.branches.selected()?.name ?? (this.store.branches.branches().length > 1 ? 'All branches' : null);
    return [this.me()?.session.tenant?.name, this.plan().title, branch, dayRange(p.from, p.to)].filter(Boolean).join(' · ');
  });
}
