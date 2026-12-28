import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronRight, lucideEllipsis, lucideFileText, lucideFolder } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { ChartNode } from '../../data-access/accounts.models';
import { formatSide, typeLabel, visibleRows } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** Deepest level an account can sit on (server: AccountNode.MaxLevel). */
const MAX_LEVEL = 8;

/** /app/accounts/chart — the tree with a balance on every node; live on postings and chart changes. */
@Component({
  selector: 'app-chart-page',
  imports: [ShortcutKey, NgScrollbar, HlmScrollAreaImports, 
    RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmDropdownMenuImports, HlmInputImports, HlmSkeletonImports,
    HlmTableImports, HasPermissionDirective, EmptyState, LivePulse, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideChevronRight, lucideEllipsis, lucideFileText, lucideFolder })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './chart.html',
})
export class ChartPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);
  private readonly canManage = this.permissions.can(Permissions.Accounts.Manage);
  private readonly canLedger = this.permissions.can(Permissions.AccountReports.View);
  private readonly branch = inject(BranchStore).selected;

  protected readonly Permissions = Permissions;
  protected readonly formatSide = formatSide;
  protected readonly typeLabel = typeLabel;
  protected readonly chart = new ResourceState<ChartNode[]>();
  protected readonly search = signal('');
  protected readonly showInactive = signal(false);
  private readonly expanded = signal<ReadonlySet<string>>(new Set());

  protected readonly rows = computed(() => visibleRows(this.chart.data() ?? [], this.expanded(), this.search(), this.showInactive()));
  protected readonly updatedAt = liveRefresh([LiveTopics.accounts, LiveTopics.parties, LiveTopics.vouchers], () => this.chart.refresh(this.api.chart()));

  constructor() {
    effect(() => {
      this.branch();   // balances follow the top-bar branch
      void this.reload();
    });
  }

  /** The tree opens collapsed (categories only); Expand all / the chevrons open it. */
  protected async reload(): Promise<void> {
    await this.chart.refresh(this.api.chart());
  }

  protected toggle(id: string): void {
    this.expanded.update((set) => {
      const next = new Set(set);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  protected expandAll(): void {
    this.expanded.set(new Set((this.chart.data() ?? []).filter((n) => !n.isPostable).map((n) => n.id)));
  }

  protected collapseAll(): void {
    this.expanded.set(new Set());
  }

  protected actionsFor(node: ChartNode): RowAction[] {
    const go = (path: unknown[], queryParams?: Record<string, string>) => void this.router.navigate(path, { queryParams });
    const actions: RowAction[] = [];
    if (this.canLedger()) actions.push({ label: 'Ledger', run: () => go(['/app/accounts/transactions/ledger', node.id]) });
    if (!this.canManage()) return actions;
    if (!node.isPostable) {
      if (node.level >= 2 && node.level < MAX_LEVEL - 1) actions.push({ label: 'Add group under it', run: () => go(['/app/accounts/chart/new'], { kind: 'group', parent: node.id }) });
      if (node.level >= 3 && node.type !== 'EmployeeAdvance') actions.push({ label: 'Add account under it', run: () => go(['/app/accounts/chart/sub-accounts/new'], { head: node.id }) });
    }
    if (node.partyId) actions.push({ label: 'Open party', run: () => go(['/app/accounts/chart/parties', node.partyId]) });
    else actions.push({ label: 'Edit', run: () => go(['/app/accounts/chart', node.id]) });
    if (!node.isSystem && !node.partyId) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(node) });
    return actions;
  }

  private async remove(node: ChartNode): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `${node.isPostable ? 'account' : 'group'} "${node.name}"`,
      description: 'Accounts with ledger entries cannot be deleted — deactivate them instead.',
      request: () => this.api.deleteAccount(node.id),
      success: `${node.name} deleted`,
    });
    if (deleted) void this.reload();
  }
}
