import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideChartLine } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { formatCompact, formatWhole } from '../../../../shared/pipes/money.pipe';
import { AccountsDashboard } from '../../../accounts/data-access/accounts.models';
import { dayRange, deltaOf, monthLong, monthShort, smoothPath } from '../../util/dashboard.util';
import { DeltaChip } from '../delta-chip/delta-chip';

const W = 600;
const H = 200;
let uid = 0;

/**
 * Income trend (six months): income as a sky area, costs as a grey line; the running month is dashed because
 * it is not finished. Headline = income this month against last month to the same day. Hover or focus a month
 * for its income, costs and profit. Spartan has no chart component: plain SVG on the chart tokens.
 */
@Component({
  selector: 'app-money-trend',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, EmptyState, DeltaChip],
  providers: [provideIcons({ lucideArrowUpRight, lucideChartLine })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideChartLine" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Income trend</h3>
        <div class="flex items-baseline gap-2">
          <span class="text-2xl font-semibold tabular-nums">{{ headline() }}</span>
          <span class="text-muted-foreground text-sm">{{ period() }}</span>
          <app-delta-chip [delta]="delta()" />
        </div>
        <div hlmCardAction class="text-muted-foreground flex items-center gap-3 text-xs">
          <span class="flex items-center gap-1.5"><span class="bg-chart-1 size-2 rounded-full"></span>Income</span>
          <span class="flex items-center gap-1.5"><span class="bg-chart-6 size-2 rounded-full"></span>Costs</span>
          <a hlmBtn variant="ghost" size="icon-sm" routerLink="/app/accounts/reports/profit-and-loss" aria-label="Profit and loss">
            <ng-icon name="lucideArrowUpRight" />
          </a>
        </div>
      </div>
      <div hlmCardContent class="flex-1">
        @if (empty()) {
          <app-empty-state title="No income or costs yet" description="Post a sale, an expense or a voucher and the months fill in." />
        } @else {
          <div class="flex gap-3">
            <div class="text-muted-foreground flex h-48 flex-col justify-between text-end text-xs tabular-nums" aria-hidden="true">
              <span>{{ axis().top }}</span><span>{{ axis().mid }}</span><span>0</span>
            </div>
            <div class="flex min-w-0 flex-1 flex-col gap-2">
              <div class="relative h-48" (pointerleave)="hover.set(null)">
                @for (p of points(); track p.month) {
                  <div class="border-border pointer-events-none absolute inset-y-0 border-l border-dashed" [style.left.%]="p.left" aria-hidden="true"></div>
                }
                <svg class="absolute inset-0 size-full overflow-visible" [attr.viewBox]="'0 0 ' + W + ' ' + H" preserveAspectRatio="none" aria-hidden="true">
                  <defs>
                    <linearGradient [attr.id]="gradientId" x1="0" x2="0" y1="0" y2="1">
                      <stop offset="0%" style="stop-color: var(--chart-1); stop-opacity: 0.35" />
                      <stop offset="100%" style="stop-color: var(--chart-1); stop-opacity: 0" />
                    </linearGradient>
                  </defs>
                  <path [attr.d]="paths().area" [attr.fill]="'url(#' + gradientId + ')'" />
                  <path [attr.d]="paths().costs" fill="none" class="stroke-chart-6" stroke-width="2" vector-effect="non-scaling-stroke" />
                  <path [attr.d]="paths().income" fill="none" class="stroke-chart-1" stroke-width="2.5" vector-effect="non-scaling-stroke" />
                  <path [attr.d]="paths().running" fill="none" class="stroke-chart-1" stroke-width="2.5" stroke-dasharray="5 5" vector-effect="non-scaling-stroke" />
                </svg>
                @if (active(); as a) {
                  <div class="bg-foreground/40 pointer-events-none absolute inset-y-0 w-px" [style.left.%]="a.left" aria-hidden="true"></div>
                  <span class="border-card bg-chart-1 pointer-events-none absolute size-3 -translate-x-1/2 -translate-y-1/2 rounded-full border-2"
                    [style.left.%]="a.left" [style.top.%]="a.incomeTop" aria-hidden="true"></span>
                  <div class="bg-popover text-popover-foreground pointer-events-none absolute top-2 z-10 flex min-w-40 flex-col gap-1 rounded-lg border p-2.5 text-xs shadow-md"
                    [style.left.%]="a.left" [class]="a.left > 60 ? '-translate-x-[calc(100%+0.75rem)]' : 'translate-x-3'">
                    <span class="text-sm font-medium">{{ a.title }}</span>
                    <span class="flex justify-between gap-4"><span class="text-muted-foreground">Income</span><span class="tabular-nums">{{ a.income }}</span></span>
                    <span class="flex justify-between gap-4"><span class="text-muted-foreground">Costs</span><span class="tabular-nums">{{ a.costs }}</span></span>
                    <span class="flex justify-between gap-4 border-t pt-1"><span class="text-muted-foreground">Profit</span>
                      <span class="font-medium tabular-nums" [class.text-destructive]="a.loss">{{ a.profit }}</span></span>
                  </div>
                }
                @for (p of points(); track p.month; let i = $index) {
                  <button type="button" class="absolute inset-y-0 -translate-x-1/2 cursor-crosshair outline-none"
                    [style.left.%]="p.left" [style.width.%]="colWidth()" [attr.aria-label]="p.label"
                    (pointerenter)="hover.set(i)" (focus)="hover.set(i)" (blur)="hover.set(null)"></button>
                }
              </div>
              <div class="text-muted-foreground flex justify-between text-xs">
                @for (p of points(); track p.month) {
                  <span [class.text-foreground]="p.current" [class.font-medium]="p.current">{{ p.short }}</span>
                }
              </div>
            </div>
          </div>
        }
      </div>
    </section>
  `,
})
export class MoneyTrend {
  readonly data = input.required<AccountsDashboard>();
  /** What the headline covers (the dashboard period). */
  readonly period = input('this month');

  protected readonly W = W;
  protected readonly H = H;
  protected readonly gradientId = `money-trend-${++uid}`;
  protected readonly hover = signal<number | null>(null);

  private readonly months = computed(() => this.data().months);
  private readonly max = computed(() => Math.max(0, ...this.months().flatMap((m) => [m.income, m.expense])));
  protected readonly empty = computed(() => this.max() === 0);
  protected readonly axis = computed(() => ({ top: formatCompact(this.max()), mid: formatCompact(this.max() / 2) }));
  protected readonly headline = computed(() => formatWhole(this.data().summary.monthIncome));
  protected readonly delta = computed(() => {
    const d = this.data();
    return deltaOf(d.summary.monthIncome, d.previousIncome, `${dayRange(d.previousFrom, d.previousTo)}: ${formatWhole(d.previousIncome)}`);
  });
  protected readonly colWidth = computed(() => 100 / Math.max(1, this.months().length - 1));

  protected readonly points = computed(() => {
    const list = this.months();
    const max = this.max() || 1;
    const last = list.length - 1;
    return list.map((m, i) => {
      const profit = m.income - m.expense;
      return {
        month: m.month,
        short: monthShort(m.month),
        current: i === last,
        left: last === 0 ? 50 : (i / last) * 100,
        x: last === 0 ? W / 2 : (i / last) * W,
        yIncome: H - (m.income / max) * (H - 8),
        yCosts: H - (m.expense / max) * (H - 8),
        label: `${monthLong(m.month)}: income ${formatWhole(m.income)}, costs ${formatWhole(m.expense)}, profit ${formatWhole(profit)}`,
      };
    });
  });

  protected readonly paths = computed(() => {
    const p = this.points();
    const income = p.map((q) => ({ x: q.x, y: q.yIncome }));
    const costs = p.map((q) => ({ x: q.x, y: q.yCosts }));
    // One smooth curve; its last segment (the running month) is drawn dashed on top of the same curve.
    const all = smoothPath(income);
    const cut = all.lastIndexOf(' C');
    const prev = income[income.length - 2];
    return {
      area: income.length > 1 ? `${all} L${W},${H} L0,${H} Z` : '',
      income: income.length > 1 ? all.slice(0, cut) : all,
      running: income.length > 1 ? `M${prev.x},${prev.y}${all.slice(cut)}` : '',
      costs: smoothPath(costs),
    };
  });

  protected readonly active = computed(() => {
    const i = this.hover();
    if (i === null) return null;
    const m = this.months()[i];
    const p = this.points()[i];
    if (!m || !p) return null;
    const profit = m.income - m.expense;
    return {
      left: p.left,
      incomeTop: (p.yIncome / H) * 100,
      title: monthLong(m.month) + (p.current ? ' (so far)' : ''),
      income: formatWhole(m.income),
      costs: formatWhole(m.expense),
      profit: formatWhole(profit),
      loss: profit < 0,
    };
  });
}
