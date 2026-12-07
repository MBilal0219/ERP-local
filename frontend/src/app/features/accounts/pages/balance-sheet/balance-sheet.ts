import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { StatementTable } from '../../components/statement-table/statement-table';
import { AccountsApi } from '../../data-access/accounts.api';
import { BalanceSheet } from '../../data-access/accounts.models';
import { fiscalYearStart, today } from '../../util/accounts.util';

/** /app/accounts/reports/balance-sheet — assets = liabilities + equity on any date. */
@Component({
  selector: 'app-balance-sheet-page',
  imports: [HlmCardImports, HlmInputImports, HlmLabelImports, HlmSkeletonImports, EmptyState, LivePulse, PageHeader, StatementTable, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header boxed title="Balance sheet" description="What the business owns, owes and is worth.">
      <app-live-pulse [at]="updatedAt()" />
      @if (report.data(); as r) {
        <app-status-badge [variant]="r.isBalanced ? 'success' : 'danger'" [text]="r.isBalanced ? 'Balanced' : 'Not balanced'" />
      }
    </app-page-header>
    <div class="flex w-44 flex-col gap-1">
      <label hlmLabel for="bs-date" class="text-xs">As on</label>
      <input hlmInput id="bs-date" type="date" [value]="asOf()" (change)="$any($event.target).value && asOf.set($any($event.target).value)" />
    </div>
    @if (report.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the balance sheet" [description]="message" />
    } @else if (report.data(); as r) {
      <div class="grid gap-6 xl:grid-cols-2">
        <section hlmCard class="shadow-card border-primary/15 rounded-2xl">
          <div hlmCardContent>
            <app-statement-table title="Assets" [rows]="r.assets" totalLabel="Total assets" [total]="r.totalAssets" [from]="from()" [to]="r.asOf" />
          </div>
        </section>
        <section hlmCard class="shadow-card border-primary/15 rounded-2xl">
          <div hlmCardContent class="flex flex-col gap-6">
            <app-statement-table title="Liabilities" [rows]="r.liabilities" totalLabel="Total liabilities" [total]="r.totalLiabilities" [from]="from()" [to]="r.asOf" />
            <app-statement-table title="Equity" [rows]="r.equity" [extra]="extra()" totalLabel="Total equity" [total]="r.totalEquity" [from]="from()" [to]="r.asOf" />
          </div>
        </section>
      </div>
    } @else {
      <div hlmSkeleton class="h-72 w-full" aria-busy="true"></div>
    }
  `,
})
export class BalanceSheetPage {
  private readonly api = inject(AccountsApi);
  private readonly branch = inject(BranchStore).selected;

  protected readonly asOf = signal(today());
  protected readonly from = computed(() => fiscalYearStart(this.asOf()));
  protected readonly report = new ResourceState<BalanceSheet>();
  protected readonly extra = computed(() => {
    const r = this.report.data();
    return r ? [{ name: 'Retained earnings (earlier years)', amount: r.retainedEarnings }, { name: 'Profit of this year', amount: r.currentProfit }].filter((x) => x.amount !== 0) : [];
  });
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers, LiveTopics.accounts], () => this.report.refresh(this.api.balanceSheet(this.asOf())));

  constructor() {
    effect(() => {
      this.branch();
      void this.report.refresh(this.api.balanceSheet(this.asOf()));
    });
  }
}
