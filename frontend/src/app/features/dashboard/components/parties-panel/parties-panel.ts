import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleCheck, lucideFileWarning, lucideReceiptText, lucideScale, lucideSparkles, lucideTrendingDown, lucideUserX, lucideUsers } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { formatCompact, formatMoney, formatWhole } from '../../../../shared/pipes/money.pipe';
import { AccountsDashboard } from '../../../accounts/data-access/accounts.models';
import { attentionItems } from '../../util/dashboard.util';

const SLICE_COLOURS = ['stroke-chart-3', 'stroke-chart-1', 'stroke-chart-2', 'stroke-chart-6'];
const DOT_COLOURS = ['bg-chart-3', 'bg-chart-1', 'bg-chart-2', 'bg-chart-6'];

/**
 * Parties at a glance: receivable and payable side by side, who the receivable is with (top three and the rest),
 * and the most urgent thing to do now in the accent card at the bottom.
 */
@Component({
  selector: 'app-parties-panel',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmTooltipImports],
  providers: [provideIcons({ lucideCircleCheck, lucideFileWarning, lucideReceiptText, lucideScale, lucideSparkles, lucideTrendingDown, lucideUserX, lucideUsers })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block xl:sticky xl:top-below-header xl:self-start' },
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideUsers" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Parties</h3>
        <div hlmCardAction>
          <a hlmBtn variant="outline" size="sm" routerLink="/app/accounts/chart/parties">All parties</a>
        </div>
      </div>
      <div hlmCardContent class="flex flex-1 flex-col gap-4">
        <div class="bg-surface-2 grid grid-cols-2 divide-x rounded-lg border">
          <div class="flex flex-col items-center gap-0.5 p-3" [hlmTooltip]="exact(data().summary.receivable)" tabindex="0">
            <span class="text-muted-foreground text-xs">Receivable</span>
            <span class="text-lg font-semibold tabular-nums">{{ compact(data().summary.receivable) }}</span>
          </div>
          <div class="flex flex-col items-center gap-0.5 p-3" [hlmTooltip]="exact(data().summary.payable)" tabindex="0">
            <span class="text-muted-foreground text-xs">Payable</span>
            <span class="text-lg font-semibold tabular-nums">{{ compact(data().summary.payable) }}</span>
          </div>
        </div>

        <div class="flex flex-col items-center gap-3">
          <div class="relative size-40">
            <svg viewBox="0 0 120 120" class="size-full -rotate-90" aria-hidden="true">
              <circle cx="60" cy="60" r="48" fill="none" class="stroke-muted" stroke-width="16" />
              @for (s of slices(); track s.key) {
                <circle cx="60" cy="60" r="48" fill="none" [class]="s.stroke" stroke-width="16" pathLength="100"
                  [attr.stroke-dasharray]="s.length + ' 100'" [attr.stroke-dashoffset]="-s.offset" />
              }
            </svg>
            <div class="absolute inset-0 flex flex-col items-center justify-center">
              <span class="text-3xl font-semibold tabular-nums">{{ data().receivableParties }}</span>
              <span class="text-muted-foreground text-xs">owe you</span>
            </div>
          </div>
          @if (slices().length) {
            <ul class="flex w-full flex-col gap-1 text-xs">
              @for (s of slices(); track s.key) {
                <li class="flex items-center gap-2" [hlmTooltip]="s.exact">
                  <span class="size-2 shrink-0 rounded-full" [class]="s.dot"></span>
                  <span class="truncate">{{ s.name }}</span>
                  <span class="text-muted-foreground ms-auto tabular-nums">{{ s.share }}</span>
                </li>
              }
            </ul>
          } @else {
            <span class="text-muted-foreground text-xs">Nobody owes you</span>
          }
        </div>

        @if (payables().length) {
          <div class="flex flex-col gap-2">
            <span class="text-muted-foreground text-xs font-medium">You pay most to</span>
            <ul class="flex flex-col gap-1.5 text-sm">
              @for (p of payables(); track p.id) {
                <li>
                  <a [routerLink]="['/app/accounts/chart/parties', p.id]" class="flex items-center gap-2 hover:underline">
                    <span class="truncate">{{ p.name }}</span>
                    <span class="ms-auto font-medium tabular-nums" [hlmTooltip]="p.exact">{{ p.amount }}</span>
                  </a>
                </li>
              }
            </ul>
          </div>
        }

        <div>
          @if (insight(); as a) {
            <div class="from-hero to-hero-to text-hero-foreground flex flex-col gap-3 rounded-lg bg-linear-to-br p-4">
              <div class="flex items-start gap-2">
                <ng-icon name="lucideSparkles" class="mt-0.5 shrink-0" />
                <div class="flex flex-col gap-0.5">
                  <span class="font-medium">{{ a.title }}</span>
                  <span class="text-sm tabular-nums opacity-90">{{ a.fact }}</span>
                </div>
              </div>
              <a hlmBtn variant="outline" size="sm" class="text-foreground dark:bg-hero-foreground/15 dark:text-hero-foreground self-start border-transparent" [routerLink]="a.link">{{ a.action }}</a>
            </div>
          } @else {
            <div class="bg-success-soft text-success flex items-center gap-2 rounded-lg p-4 text-sm font-medium">
              <ng-icon name="lucideCircleCheck" />All clear
            </div>
          }
        </div>
      </div>
    </section>
  `,
})
export class PartiesPanel {
  readonly data = input.required<AccountsDashboard>();
  readonly period = input('this month');
  readonly canPost = input(false);

  protected readonly insight = computed(() => attentionItems(this.data(), this.canPost(), this.period()).find((a) => a.urgent) ?? null);

  protected readonly slices = computed(() => {
    const d = this.data();
    const total = d.summary.receivable;
    if (total <= 0) return [];
    const top = d.topReceivables.slice(0, 3);
    const rest = total - top.reduce((sum, p) => sum + p.balance, 0);
    const parts = [...top.map((p) => ({ key: p.id, name: p.name, value: p.balance }))];
    if (rest > 0.005) parts.push({ key: 'others', name: `Others (${d.receivableParties - top.length})`, value: rest });
    let offset = 0;
    return parts.map((p, i) => {
      const length = (p.value / total) * 100;
      const slice = {
        key: p.key,
        name: p.name,
        length,
        offset,
        stroke: p.key === 'others' ? SLICE_COLOURS[3] : SLICE_COLOURS[i],
        dot: p.key === 'others' ? DOT_COLOURS[3] : DOT_COLOURS[i],
        share: length > 0 && length < 1 ? '<1%' : `${Math.trunc(length)}%`,
        exact: formatWhole(p.value),
      };
      offset += length;
      return slice;
    });
  });

  protected readonly payables = computed(() =>
    this.data().topPayables.slice(0, 3).map((p) => ({ id: p.id, name: p.name, amount: formatCompact(p.balance), exact: formatWhole(p.balance) })),
  );

  protected compact(value: number): string {
    return formatCompact(value);
  }

  protected exact(value: number): string {
    return formatMoney(value);
  }
}
