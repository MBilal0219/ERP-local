import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { map } from 'rxjs';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { AccountsDashboard, VoucherRow } from '../../../accounts/data-access/accounts.models';
import { AttentionList } from '../attention-list/attention-list';
import { CashPosition } from '../cash-position/cash-position';
import { MoneyTrend } from '../money-trend/money-trend';
import { PartiesPanel } from '../parties-panel/parties-panel';
import { PartyCards } from '../party-cards/party-cards';
import { ProfitBars } from '../profit-bars/profit-bars';
import { RecentVouchers } from '../recent-vouchers/recent-vouchers';

/**
 * The money part of the dashboard (owner's reference layout of 2026-12-09, finance playbook):
 * question — "is the money OK today, and what needs me?".
 *   left:  income trend · cash position (gauge) · profit (bars)
 *          who owes you / whom you owe · needs attention
 *   right: parties (receivable vs payable, who the receivable is with, the most urgent action)
 *   below: latest vouchers
 * Follows every posting and the top-bar branch.
 */
@Component({
  selector: 'app-accounts-overview',
  imports: [
    HlmSkeletonImports, AttentionList, CashPosition, FormErrorAlert, MoneyTrend, PartiesPanel, PartyCards, ProfitBars, RecentVouchers,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let d = dashboard.data();
    @if (dashboard.error(); as error) {
      <app-form-error-alert [message]="error" />
    }

    @if (d) {
      <div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_20rem]">
        <div class="grid content-start gap-4 md:grid-cols-2 xl:grid-cols-4">
          <app-money-trend class="md:col-span-2" [data]="d" />
          <app-cash-position [summary]="d.summary" />
          <app-profit-bars [data]="d" />
          <app-party-cards class="md:col-span-2" [data]="d" />
          <app-attention-list class="md:col-span-2" [data]="d" [canPost]="canPost()" />
          <!-- In the left column so the Parties panel stays in view (sticky) while the vouchers scroll past. -->
          @if (canVouchers()) {
            <app-recent-vouchers class="md:col-span-2 xl:col-span-4" [rows]="vouchers.data()" />
          }
        </div>
        <app-parties-panel [data]="d" [canPost]="canPost()" />
      </div>
    } @else if (!dashboard.error()) {
      <div class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_20rem]" aria-busy="true" aria-label="Loading">
        <div class="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
          <hlm-skeleton class="h-72 rounded-xl md:col-span-2" />
          <hlm-skeleton class="h-72 rounded-xl" />
          <hlm-skeleton class="h-72 rounded-xl" />
          <hlm-skeleton class="h-56 rounded-xl md:col-span-2" />
          <hlm-skeleton class="h-56 rounded-xl md:col-span-2" />
        </div>
        <hlm-skeleton class="h-full min-h-72 rounded-xl" />
      </div>
    }

  `,
  host: { class: 'flex flex-col gap-4' },
})
export class AccountsOverview {
  private readonly api = inject(AccountsApi);
  private readonly branch = inject(BranchStore).selected;
  private readonly permissions = inject(PermissionService);

  protected readonly canPost = this.permissions.can(Permissions.Vouchers.Create);
  protected readonly canVouchers = this.permissions.can(Permissions.Vouchers.View);
  protected readonly dashboard = new ResourceState<AccountsDashboard>();
  protected readonly vouchers = new ResourceState<VoucherRow[]>();

  constructor() {
    effect(() => {
      this.branch();
      this.reload();
    });
    liveRefresh([LiveTopics.vouchers, LiveTopics.accounts, LiveTopics.parties], () => this.reload());
  }

  private reload(): Promise<unknown> {
    return Promise.all([
      this.dashboard.refresh(this.api.dashboard()),
      this.canVouchers() ? this.vouchers.refresh(this.api.vouchers({ page: 1, pageSize: 6 }).pipe(map((p) => p.items))) : null,
    ]);
  }
}
