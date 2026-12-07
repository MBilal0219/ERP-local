import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { DateRange, DateSpan, thisMonth } from '../../components/date-range/date-range';
import { StatementTable } from '../../components/statement-table/statement-table';
import { AccountsApi } from '../../data-access/accounts.api';
import { ProfitAndLoss } from '../../data-access/accounts.models';

/** /app/accounts/reports/profit-and-loss — gross and net profit of any period (and branch). */
@Component({
  selector: 'app-profit-and-loss-page',
  imports: [HlmCardImports, HlmSkeletonImports, DateRange, EmptyState, LivePulse, MoneyPipe, PageHeader, StatementTable],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header boxed title="Profit and loss" description="What was earned, what it cost and what is left.">
      <app-live-pulse [at]="updatedAt()" />
    </app-page-header>
    <app-date-range [(span)]="span" />
    @if (report.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load profit and loss" [description]="message" />
    } @else if (report.data(); as r) {
      <section hlmCard class="shadow-card border-primary/15 rounded-2xl">
        <div hlmCardContent class="flex flex-col gap-6">
          <app-statement-table title="Income" [rows]="r.income" totalLabel="Total income" [total]="r.totalIncome" [from]="r.from" [to]="r.to" />
          <app-statement-table title="Cost of sales" [rows]="r.costOfSales" totalLabel="Total cost of sales" [total]="r.totalCostOfSales" [from]="r.from" [to]="r.to" />
          <p class="bg-surface-2 flex justify-between rounded-lg p-3 font-semibold"><span>Gross profit</span><span class="tabular-nums" [class.text-destructive]="r.grossProfit < 0">{{ r.grossProfit | money }}</span></p>
          <app-statement-table title="Expenses" [rows]="r.expenses" totalLabel="Total expenses" [total]="r.totalExpenses" [from]="r.from" [to]="r.to" />
          <p class="bg-surface-2 flex justify-between rounded-lg p-3 text-lg font-semibold">
            <span>{{ r.netProfit < 0 ? 'Net loss' : 'Net profit' }}</span><span class="tabular-nums" [class.text-destructive]="r.netProfit < 0">{{ r.netProfit | money }}</span>
          </p>
        </div>
      </section>
    } @else {
      <div hlmSkeleton class="h-72 w-full" aria-busy="true"></div>
    }
  `,
})
export class ProfitAndLossPage {
  private readonly api = inject(AccountsApi);
  private readonly branch = inject(BranchStore).selected;

  protected readonly span = signal<DateSpan>(thisMonth());
  protected readonly report = new ResourceState<ProfitAndLoss>();
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers, LiveTopics.accounts], () => this.report.refresh(this.request()));

  constructor() {
    effect(() => {
      this.branch();
      void this.report.refresh(this.request());
    });
  }

  private request() {
    return this.api.profitAndLoss(this.span().from, this.span().to);
  }
}
