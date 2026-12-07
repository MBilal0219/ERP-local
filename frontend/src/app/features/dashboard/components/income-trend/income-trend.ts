import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { formatCompact, formatWhole } from '../../../../shared/pipes/money.pipe';
import { DashboardMonth } from '../../../accounts/data-access/accounts.models';

/**
 * Income vs costs, one pair of bars per month (dashboard-design: length for quantity, money in the brand hue,
 * costs grey). The running month is drawn faded with a dashed outline: it is not finished yet.
 * Spartan has no chart component; these are plain bars on the theme tokens.
 */
@Component({
  selector: 'app-income-trend',
  imports: [RouterLink, HlmCardImports, HlmTooltipImports, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle>Income vs costs</h3>
        <p hlmCardDescription>Last 6 months</p>
        <div hlmCardAction class="text-muted-foreground flex items-center gap-4 text-xs">
          <span class="flex items-center gap-1.5"><span class="bg-primary size-2.5 rounded-sm"></span>Income</span>
          <span class="flex items-center gap-1.5"><span class="bg-muted-foreground/40 size-2.5 rounded-sm"></span>Costs</span>
        </div>
      </div>
      <div hlmCardContent class="flex-1">
        @if (empty()) {
          <app-empty-state title="No income or costs yet" description="Post a sale, an expense or a voucher and the months fill in." />
        } @else {
          <div class="flex gap-2">
            <div class="text-muted-foreground flex h-60 flex-col justify-between pb-0 text-end text-xs tabular-nums">
              <span>{{ axisTop() }}</span>
              <span>{{ axisMid() }}</span>
              <span>0</span>
            </div>
            <div class="relative flex-1">
            <div class="pointer-events-none absolute inset-x-0 top-0 h-60 border-y border-dashed" aria-hidden="true"></div>
            <div class="pointer-events-none absolute inset-x-0 top-30 border-t border-dashed" aria-hidden="true"></div>
            <ol class="relative flex gap-2 sm:gap-4" aria-label="Income and costs per month">
              @for (m of bars(); track m.month) {
                <li class="flex min-w-0 flex-1 flex-col items-center gap-2" [hlmTooltip]="m.tip" [attr.aria-label]="m.tip" tabindex="0">
                  <div class="flex h-60 w-full items-end justify-center gap-1">
                    <div class="w-full max-w-7 rounded-t-sm transition-[height] duration-300 motion-reduce:transition-none"
                      [class]="m.current ? 'border-primary bg-primary/40 border border-b-0 border-dashed' : 'bg-primary'"
                      [style.height.%]="m.incomePct"></div>
                    <div class="bg-muted-foreground/40 w-full max-w-7 rounded-t-sm transition-[height] duration-300 motion-reduce:transition-none"
                      [class.opacity-60]="m.current" [style.height.%]="m.expensePct"></div>
                  </div>
                  <div class="flex flex-col items-center text-xs leading-tight">
                    <span [class]="m.current ? 'font-medium' : 'text-muted-foreground'">{{ m.label }}</span>
                    <span class="tabular-nums" [class]="m.profit < 0 ? 'text-destructive' : 'text-muted-foreground'">{{ m.profitText }}</span>
                  </div>
                </li>
              }
            </ol>
            </div>
          </div>
        }
      </div>
      <div hlmCardFooter class="text-muted-foreground justify-between gap-2 text-sm">
        <span class="tabular-nums">Profit, 6 months · <span class="text-foreground font-medium">{{ total() }}</span></span>
        <a routerLink="/app/accounts/reports/profit-and-loss" class="text-primary underline-offset-4 hover:underline">Profit and loss</a>
      </div>
    </section>
  `,
})
export class IncomeTrend {
  readonly months = input.required<DashboardMonth[]>();

  private readonly max = computed(() => Math.max(0, ...this.months().flatMap((m) => [m.income, m.expense])));
  protected readonly empty = computed(() => this.max() === 0);
  protected readonly axisTop = computed(() => formatCompact(this.max()));
  protected readonly axisMid = computed(() => formatCompact(this.max() / 2));
  protected readonly total = computed(() => formatWhole(this.months().reduce((sum, m) => sum + m.income - m.expense, 0)));

  protected readonly bars = computed(() => {
    const max = this.max() || 1;
    const list = this.months();
    return list.map((m, i) => {
      const date = new Date(`${m.month}T00:00:00`);
      const label = date.toLocaleString('en-US', { month: 'short' });
      const profit = m.income - m.expense;
      const current = i === list.length - 1;
      return {
        month: m.month,
        label,
        current,
        profit,
        profitText: profit === 0 ? '—' : formatCompact(profit),
        incomePct: Math.max(0, (m.income / max) * 100),
        expensePct: Math.max(0, (m.expense / max) * 100),
        tip: `${date.toLocaleString('en-US', { month: 'long', year: 'numeric' })}${current ? ' (so far)' : ''} · `
          + `Income ${formatWhole(m.income)} · Costs ${formatWhole(m.expense)} · Profit ${formatWhole(profit)}`,
      };
    });
  });
}
