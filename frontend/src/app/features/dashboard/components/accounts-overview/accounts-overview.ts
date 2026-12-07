import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { map } from 'rxjs';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatCard, StatDelta } from '../../../../shared/components/stat-card/stat-card';
import { formatCompact, formatMoney, formatWhole } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { AccountsDashboard, VoucherRow } from '../../../accounts/data-access/accounts.models';
import { AttentionList } from '../attention-list/attention-list';
import { IncomeTrend } from '../income-trend/income-trend';
import { PartyBalances } from '../party-balances/party-balances';
import { RecentVouchers } from '../recent-vouchers/recent-vouchers';

/**
 * The money part of the dashboard (dashboard-design "Control center" layout, finance playbook):
 * question — "is the money OK today, and what needs me?".
 *   1. KPI row: cash & bank · receivable · payable · profit this month vs last month to the same day
 *   2. income vs costs (6 months) · needs attention, each with its action
 *   3. who owes you · whom you owe · recent vouchers
 * Follows every posting and the top-bar branch.
 */
@Component({
  selector: 'app-accounts-overview',
  imports: [AttentionList, FormErrorAlert, IncomeTrend, PartyBalances, RecentVouchers, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let d = dashboard.data();
    @if (dashboard.error(); as error) {
      <app-form-error-alert [message]="error" />
    }

    <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <app-stat-card label="Cash & bank" icon="lucideBanknote" [loading]="!d" [value]="whole(liquid())"
        [exact]="d ? 'Cash ' + exact(d.summary.cash) + ' · Bank ' + exact(d.summary.bank) : null"
        [hint]="d ? 'Cash ' + compact(d.summary.cash) + ' · Bank ' + compact(d.summary.bank) : null" link="/app/accounts/chart" />
      <app-stat-card label="Receivable" icon="lucideUsers" [loading]="!d" [value]="whole(d?.summary?.receivable)"
        [exact]="exact(d?.summary?.receivable)" [alert]="(d?.overCreditLimit ?? 0) > 0"
        [hint]="d ? parties(d.receivableParties) + (d.overCreditLimit ? ' · ' + d.overCreditLimit + ' over limit' : '') : null"
        link="/app/accounts/parties" />
      <app-stat-card label="Payable" icon="lucideStore" [loading]="!d" [value]="whole(d?.summary?.payable)"
        [exact]="exact(d?.summary?.payable)" [hint]="d ? parties(d.payableParties) : null" link="/app/accounts/parties" />
      <app-stat-card label="Profit this month" icon="lucideActivity" [loading]="!d" [value]="whole(d?.summary?.monthProfit)"
        [exact]="exact(d?.summary?.monthProfit)" [delta]="profitDelta()" [alert]="(d?.summary?.monthProfit ?? 0) < 0"
        [hint]="d ? 'Income ' + compact(d.summary.monthIncome) + ' · Costs ' + compact(d.summary.monthExpense) : null"
        link="/app/accounts/reports/profit-and-loss" />
    </div>

    @if (d) {
      <div class="grid gap-4 xl:grid-cols-3">
        <div class="xl:col-span-2"><app-income-trend [months]="d.months" /></div>
        <app-attention-list [data]="d" [canPost]="canPost()" />
      </div>

      <div class="grid gap-4 lg:grid-cols-2 xl:grid-cols-3">
        <app-party-balances title="Who owes you" emptyText="Nobody owes you" [parties]="d.topReceivables"
          [count]="d.receivableParties" [total]="d.summary.receivable" />
        <app-party-balances title="Whom you owe" emptyText="You owe nobody" [parties]="d.topPayables"
          [count]="d.payableParties" [total]="d.summary.payable" />
        @if (canVouchers()) {
          <div class="lg:col-span-2 xl:col-span-1"><app-recent-vouchers [rows]="vouchers.data()" /></div>
        }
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

  protected readonly liquid = computed(() => {
    const s = this.dashboard.data()?.summary;
    return s ? s.cash + s.bank : null;
  });

  /** Profit vs last month up to the same day; a tiny or empty base reads "was X" in grey, never a wild percentage. */
  protected readonly profitDelta = computed<StatDelta | null>(() => {
    const d = this.dashboard.data();
    if (!d) return null;
    const now = d.summary.monthProfit;
    const was = d.previousIncome - d.previousExpense;
    const baseline = `${this.range(d.previousFrom, d.previousTo)}: ${formatWhole(was)}`;
    if (now === 0 && was === 0) return null;
    if (now === was) return { text: 'No change', direction: 'flat', tone: 'neutral', baseline };
    const direction = now > was ? 'up' : 'down';
    // A percentage means nothing across zero or from an empty month: show what it was instead.
    if (was <= 0 || now < 0) return { text: `was ${formatCompact(was)}`, direction, tone: was === 0 ? 'neutral' : direction === 'up' ? 'good' : 'bad', baseline };
    const pct = Math.trunc(((now - was) / was) * 1000) / 10;
    return { text: `${pct > 0 ? '+' : ''}${pct}%`, direction, tone: pct > 0 ? 'good' : 'bad', baseline };
  });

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

  protected whole(value: number | null | undefined): string | null {
    return value === null || value === undefined ? null : formatWhole(value);
  }

  protected exact(value: number | null | undefined): string | null {
    return value === null || value === undefined ? null : formatMoney(value);
  }

  protected compact(value: number): string {
    return formatCompact(value);
  }

  protected parties(n: number): string {
    return `${n} ${n === 1 ? 'party' : 'parties'}`;
  }

  private range(from: string, to: string): string {
    const a = new Date(`${from}T00:00:00`);
    const b = new Date(`${to}T00:00:00`);
    return `${a.getDate()}–${b.getDate()} ${b.toLocaleString('en-US', { month: 'short' })}`;
  }
}
