import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { DashboardStore } from '../../data-access/dashboard.store';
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
 * Data and filters (period, top-bar branch) come from DashboardStore.
 */
@Component({
  selector: 'app-accounts-overview',
  imports: [
    HlmSkeletonImports, AttentionList, CashPosition, FormErrorAlert, MoneyTrend, PartiesPanel, PartyCards, ProfitBars, RecentVouchers,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let d = store.money.data();
    @if (store.money.error(); as error) {
      <app-form-error-alert [message]="error" />
    }

    @if (d) {
      <div class="grid grid-cols-[minmax(0,1fr)] gap-4 xl:grid-cols-[minmax(0,1fr)_20rem]">
        <div class="grid grid-cols-[minmax(0,1fr)] content-start gap-4 md:grid-cols-2 xl:grid-cols-4">
          <app-money-trend class="md:col-span-2" [data]="d" [period]="store.periodText()" />
          <app-cash-position [summary]="d.summary" />
          <app-profit-bars [data]="d" [period]="store.periodText()" />
          <app-party-cards class="md:col-span-2" [data]="d" />
          <app-attention-list class="md:col-span-2" [data]="d" [canPost]="canPost()" [period]="store.periodText()" />
          <!-- In the left column so the Parties panel stays in view (sticky) while the vouchers scroll past. -->
          @if (store.canVouchers()) {
            <app-recent-vouchers class="md:col-span-2 xl:col-span-4" [rows]="store.vouchers.data()" />
          }
        </div>
        <app-parties-panel [data]="d" [canPost]="canPost()" [period]="store.periodText()" />
      </div>
    } @else if (!store.money.error()) {
      <div class="grid grid-cols-[minmax(0,1fr)] gap-4 xl:grid-cols-[minmax(0,1fr)_20rem]" aria-busy="true" aria-label="Loading">
        <div class="grid grid-cols-[minmax(0,1fr)] gap-4 md:grid-cols-2 xl:grid-cols-4">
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
  protected readonly store = inject(DashboardStore);
  protected readonly canPost = inject(PermissionService).can(Permissions.Vouchers.Create);
}
