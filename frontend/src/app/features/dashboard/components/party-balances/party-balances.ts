import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { formatMoney, formatWhole } from '../../../../shared/pipes/money.pipe';
import { DashboardParty } from '../../../accounts/data-access/accounts.models';

/**
 * Ranked party balances (who owes you / whom you owe): name, amount, and a slim share bar of the side's total along
 * the row's bottom edge (dashboard-design: share bars). A party over its credit limit carries its flag on the row.
 */
@Component({
  selector: 'app-party-balances',
  imports: [RouterLink, HlmCardImports, HlmTooltipImports, EmptyState, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle>{{ title() }}</h3>
        <p hlmCardDescription class="tabular-nums">{{ count() }} {{ count() === 1 ? 'party' : 'parties' }} · {{ totalText() }}</p>
      </div>
      <div hlmCardContent class="flex-1">
        @if (rows().length === 0) {
          <app-empty-state [title]="emptyText()" />
        } @else {
          <ol class="flex flex-col">
            @for (p of rows(); track p.id; let i = $index) {
              <li>
                <a [routerLink]="['/app/accounts/parties', p.id]"
                  class="hover:bg-muted/50 focus-visible:ring-ring relative flex items-center gap-3 rounded-md px-2 py-2.5 outline-none focus-visible:ring-2">
                  <span class="text-muted-foreground w-4 text-xs tabular-nums">{{ i + 1 }}</span>
                  <span class="flex min-w-0 flex-1 flex-col">
                    <span class="truncate text-sm font-medium" [title]="p.name">{{ p.name }}</span>
                    <span class="text-muted-foreground text-xs">{{ p.code }}</span>
                  </span>
                  @if (p.over) {
                    <app-status-badge variant="warning" text="Over limit" />
                  }
                  <span class="text-sm font-medium tabular-nums" [hlmTooltip]="p.exact">{{ p.amount }}</span>
                  <span class="bg-muted absolute inset-x-2 bottom-0 h-[3px] overflow-hidden rounded-full" aria-hidden="true">
                    <span class="bg-primary/60 block h-full rounded-full" [style.width.%]="p.share"></span>
                  </span>
                </a>
              </li>
            }
          </ol>
        }
      </div>
      <div hlmCardFooter class="justify-end">
        <a [routerLink]="link()" class="text-primary text-sm underline-offset-4 hover:underline">All parties</a>
      </div>
    </section>
  `,
})
export class PartyBalances {
  readonly title = input.required<string>();
  readonly parties = input.required<DashboardParty[]>();
  readonly count = input.required<number>();
  readonly total = input.required<number>();
  readonly emptyText = input('No balances');
  readonly link = input('/app/accounts/parties');

  protected readonly totalText = computed(() => formatWhole(this.total()));
  protected readonly rows = computed(() => {
    const total = this.total() || 1;
    return this.parties().map((p) => ({
      ...p,
      amount: formatWhole(p.balance),
      exact: formatMoney(p.balance),
      share: Math.min(100, (p.balance / total) * 100),
      over: p.creditLimit !== null && p.creditLimit > 0 && p.balance > p.creditLimit,
    }));
  });
}
