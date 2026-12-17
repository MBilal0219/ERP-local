import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideTrendingUp } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { formatWhole } from '../../../../shared/pipes/money.pipe';
import { AccountsDashboard } from '../../../accounts/data-access/accounts.models';
import { dayRange, deltaOf, monthLong, monthShort } from '../../util/dashboard.util';
import { DeltaChip } from '../delta-chip/delta-chip';

/**
 * Profit this month (vs last month to the same day) and the last four months as bars: the running month is the
 * lit sky bar, earlier months pale; a loss month is a pale red bar (its height is the size of the loss).
 */
@Component({
  selector: 'app-profit-bars',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmTooltipImports, DeltaChip],
  providers: [provideIcons({ lucideArrowUpRight, lucideTrendingUp })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideTrendingUp" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Profit</h3>
        <div hlmCardAction>
          <a hlmBtn variant="ghost" size="icon-sm" routerLink="/app/accounts/reports/profit-and-loss" aria-label="Profit and loss">
            <ng-icon name="lucideArrowUpRight" />
          </a>
        </div>
      </div>
      <div hlmCardContent class="flex flex-1 flex-col gap-4">
        <div class="flex flex-col gap-1">
          <div class="flex flex-wrap items-center gap-2">
            <span class="text-2xl font-semibold tabular-nums" [class.text-destructive]="loss()">{{ headline() }}</span>
            <app-delta-chip [delta]="delta()" />
          </div>
          <span class="text-muted-foreground block text-xs first-letter:uppercase">{{ period() }}</span>
        </div>
        <ol class="flex min-h-36 flex-1 items-end gap-2" aria-label="Profit per month">
          @for (b of bars(); track b.month) {
            <li class="flex h-full flex-1 flex-col items-center justify-end gap-1.5" [hlmTooltip]="b.tip" [attr.aria-label]="b.tip" tabindex="0">
              <div class="bg-muted relative w-full flex-1 overflow-hidden rounded-lg">
                <div class="absolute inset-x-0 bottom-0 rounded-lg transition-[height] duration-300 motion-reduce:transition-none"
                  [class]="b.fill" [style.height.%]="b.pct"></div>
              </div>
              <span class="text-xs" [class]="b.current ? 'font-medium' : 'text-muted-foreground'">{{ b.label }}</span>
            </li>
          }
        </ol>
      </div>
    </section>
  `,
})
export class ProfitBars {
  readonly data = input.required<AccountsDashboard>();
  /** What the headline covers (the dashboard period). */
  readonly period = input('this month');

  protected readonly loss = computed(() => this.data().summary.monthProfit < 0);
  protected readonly headline = computed(() => formatWhole(this.data().summary.monthProfit));
  protected readonly delta = computed(() => {
    const d = this.data();
    const was = d.previousIncome - d.previousExpense;
    return deltaOf(d.summary.monthProfit, was, `${dayRange(d.previousFrom, d.previousTo)}: ${formatWhole(was)}`);
  });

  protected readonly bars = computed(() => {
    const months = this.data().months.slice(-4);
    const max = Math.max(1, ...months.map((m) => Math.abs(m.income - m.expense)));
    const last = months.length - 1;
    return months.map((m, i) => {
      const profit = m.income - m.expense;
      const current = i === last;
      return {
        month: m.month,
        label: monthShort(m.month),
        current,
        pct: (Math.abs(profit) / max) * 100,
        fill: profit < 0 ? 'bg-destructive/30' : current ? 'bg-linear-to-t from-chart-1 to-chart-1/50' : 'bg-chart-1/25',
        tip: `${monthLong(m.month)}${current ? ' (so far)' : ''} · ${profit < 0 ? 'Loss' : 'Profit'} ${formatWhole(profit)}`,
      };
    });
  });
}
