import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideUsers } from '@ng-icons/lucide';
import { HlmAvatarImports } from '@spartan-ng/helm/avatar';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { formatMoney, formatWhole } from '../../../../shared/pipes/money.pipe';
import { AccountsDashboard, DashboardParty } from '../../../accounts/data-access/accounts.models';
import { initials } from '../../util/dashboard.util';

type Side = 'owes' | 'owe';

/** Biggest balances as tiles: who owes you, or whom you owe. Over-limit parties carry a red chip; a tile opens the party. */
@Component({
  selector: 'app-party-cards',
  imports: [RouterLink, NgIcon, HlmAvatarImports, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmTabsImports, EmptyState],
  providers: [provideIcons({ lucideArrowUpRight, lucideUsers })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2">
          <ng-icon name="lucideUsers" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />
          {{ side() === 'owes' ? 'Who owes you' : 'Whom you owe' }}
          <span class="bg-muted text-muted-foreground rounded-full px-2 text-xs font-medium tabular-nums">{{ count() }}</span>
        </h3>
        <div hlmCardAction>
          <div hlmTabs [tab]="side()" (tabActivated)="side.set($any($event))">
            <div hlmTabsList aria-label="Balances">
              <button hlmTabsTrigger="owes">Receivable</button>
              <button hlmTabsTrigger="owe">Payable</button>
            </div>
          </div>
        </div>
      </div>
      <div hlmCardContent class="flex-1">
        @if (parties().length === 0) {
          <app-empty-state [title]="side() === 'owes' ? 'Nobody owes you' : 'You owe nobody'" />
        } @else {
          <ul class="grid gap-3 sm:grid-cols-3">
            @for (p of parties(); track p.id) {
              <li>
                <a [routerLink]="['/app/accounts/chart/parties', p.id]"
                  class="bg-surface-2 hover:border-primary/40 focus-visible:ring-ring/50 group flex h-full flex-col gap-3 rounded-lg border p-3 transition-colors outline-none focus-visible:ring-3">
                  <div class="flex items-start justify-between gap-2">
                    <hlm-avatar>
                      <span hlmAvatarFallback class="bg-secondary text-secondary-foreground text-xs font-medium">{{ p.initials }}</span>
                    </hlm-avatar>
                    @if (p.over) {
                      <span hlmBadge variant="destructive">Over limit</span>
                    }
                  </div>
                  <div class="flex min-w-0 flex-col">
                    <span class="truncate font-medium">{{ p.name }}</span>
                    <span class="text-muted-foreground text-xs">{{ p.code }}</span>
                  </div>
                  <div class="mt-auto flex items-center justify-between gap-2">
                    <span class="font-semibold tabular-nums" [attr.title]="p.exact">{{ p.amount }}</span>
                    <ng-icon name="lucideArrowUpRight" class="text-muted-foreground group-hover:text-foreground" />
                  </div>
                </a>
              </li>
            }
          </ul>
        }
      </div>
    </section>
  `,
})
export class PartyCards {
  readonly data = input.required<AccountsDashboard>();

  protected readonly side = signal<Side>('owes');

  protected readonly count = computed(() => (this.side() === 'owes' ? this.data().receivableParties : this.data().payableParties));

  protected readonly parties = computed(() => {
    const list: DashboardParty[] = this.side() === 'owes' ? this.data().topReceivables : this.data().topPayables;
    return list.slice(0, 3).map((p) => ({
      id: p.id,
      name: p.name,
      code: p.code,
      initials: initials(p.name),
      amount: formatWhole(p.balance),
      exact: formatMoney(p.balance),
      over: this.side() === 'owes' && p.creditLimit !== null && p.creditLimit > 0 && p.balance > p.creditLimit,
    }));
  });
}
