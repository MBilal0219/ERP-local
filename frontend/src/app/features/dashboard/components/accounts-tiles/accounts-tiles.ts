import { ChangeDetectionStrategy, Component, effect, inject } from '@angular/core';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { AccountsSummary } from '../../../accounts/data-access/accounts.models';

/** Money tiles of the dashboard: follow every posting and the top-bar branch. */
@Component({
  selector: 'app-accounts-tiles',
  imports: [StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let s = summary.data();
    <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <app-stat-card label="Cash in hand" icon="lucideBanknote" [value]="money(s?.cash)" [loading]="!s" hint="All cash accounts" link="/app/accounts/chart" />
      <app-stat-card label="Bank" icon="lucideBuilding2" [value]="money(s?.bank)" [loading]="!s" [hint]="'Cheques in hand ' + money(s?.chequesInHand)" link="/app/accounts/chart" />
      <app-stat-card label="Receivable" icon="lucideUsers" [value]="money(s?.receivable)" [loading]="!s" hint="Parties owe you" link="/app/accounts/parties" />
      <app-stat-card label="Payable" icon="lucideStore" [value]="money(s?.payable)" [loading]="!s" hint="You owe parties" link="/app/accounts/parties" />
      <app-stat-card label="Income this month" icon="lucideActivity" [value]="money(s?.monthIncome)" [loading]="!s" hint="Sales and other income" link="/app/accounts/reports/profit-and-loss" />
      <app-stat-card label="Costs this month" icon="lucideActivity" [value]="money(s?.monthExpense)" [loading]="!s" hint="Cost of sales and expenses" link="/app/accounts/reports/profit-and-loss" />
      <app-stat-card label="Profit this month" icon="lucideActivity" [value]="money(s?.monthProfit)" [loading]="!s" hint="Income minus costs" link="/app/accounts/reports/profit-and-loss" />
      <app-stat-card label="Vouchers today" icon="lucideCalendarClock" [value]="s?.todayVouchers ?? null" [loading]="!s" hint="Posted for today" link="/app/accounts/vouchers" />
    </div>
  `,
})
export class AccountsTiles {
  private readonly api = inject(AccountsApi);
  private readonly branch = inject(BranchStore).selected;

  protected readonly summary = new ResourceState<AccountsSummary>();

  constructor() {
    effect(() => {
      this.branch();
      void this.summary.refresh(this.api.summary());
    });
    liveRefresh([LiveTopics.vouchers, LiveTopics.accounts, LiveTopics.parties], () => this.summary.refresh(this.api.summary()));
  }

  protected money(value: number | undefined): string {
    return formatMoney(value ?? 0);
  }
}
