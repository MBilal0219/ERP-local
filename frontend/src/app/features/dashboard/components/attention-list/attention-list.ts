import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleCheck, lucideFileWarning, lucideReceiptText, lucideScale, lucideTrendingDown, lucideUserX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { formatWhole } from '../../../../shared/pipes/money.pipe';
import { AccountsDashboard } from '../../../accounts/data-access/accounts.models';

interface Attention {
  icon: string;
  title: string;
  fact: string;
  action: string;
  link: string;
  /** warning = act today; muted = worth a look */
  urgent: boolean;
}

/**
 * "Needs attention": each problem rule from the books with its action beside it (dashboard-design: monitor →
 * act). Calm when nothing is wrong: one "All clear" line.
 */
@Component({
  selector: 'app-attention-list',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmItemImports],
  providers: [provideIcons({ lucideCircleCheck, lucideFileWarning, lucideReceiptText, lucideScale, lucideTrendingDown, lucideUserX })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle>Needs attention</h3>
        <p hlmCardDescription>{{ items().length === 0 ? 'Nothing open' : items().length + ' open' }}</p>
      </div>
      <div hlmCardContent>
        @if (items().length === 0) {
          <div hlmItem variant="muted" size="sm">
            <div hlmItemMedia variant="icon" class="text-success"><ng-icon name="lucideCircleCheck" /></div>
            <div hlmItemContent>
              <div hlmItemTitle>All clear</div>
              <p hlmItemDescription>No cheques waiting, no party over its limit.</p>
            </div>
          </div>
        } @else {
          <div hlmItemGroup class="gap-2">
            @for (a of items(); track a.title) {
              <div hlmItem variant="outline" size="sm" [class.border-warning]="a.urgent">
                <div hlmItemMedia variant="icon" [class]="a.urgent ? 'text-warning' : 'text-muted-foreground'"><ng-icon [name]="a.icon" /></div>
                <div hlmItemContent>
                  <div hlmItemTitle>{{ a.title }}</div>
                  <p hlmItemDescription class="tabular-nums">{{ a.fact }}</p>
                </div>
                <div hlmItemActions>
                  <a hlmBtn variant="outline" size="sm" [routerLink]="a.link">{{ a.action }}</a>
                </div>
              </div>
            }
          </div>
        }
      </div>
    </section>
  `,
})
export class AttentionList {
  readonly data = input.required<AccountsDashboard>();
  readonly canPost = input(false);

  protected readonly items = computed<Attention[]>(() => {
    const d = this.data();
    const s = d.summary;
    const list: Attention[] = [];
    if (s.chequesInHand > 0) {
      list.push({
        icon: 'lucideReceiptText', title: 'Cheques in hand', fact: formatWhole(s.chequesInHand), urgent: true,
        action: this.canPost() ? 'Deposit' : 'View', link: this.canPost() ? '/app/accounts/vouchers/new/transfer' : '/app/accounts/chart',
      });
    }
    if (d.overCreditLimit > 0) {
      list.push({
        icon: 'lucideUserX', title: 'Over credit limit', fact: `${d.overCreditLimit} ${d.overCreditLimit === 1 ? 'party' : 'parties'}`,
        urgent: true, action: 'Review', link: '/app/accounts/parties',
      });
    }
    if (s.monthProfit < 0) {
      list.push({
        icon: 'lucideTrendingDown', title: 'Loss this month', fact: formatWhole(s.monthProfit), urgent: true,
        action: 'Profit and loss', link: '/app/accounts/reports/profit-and-loss',
      });
    }
    const liquid = s.cash + s.bank;
    if (s.payable > 0 && s.payable > liquid) {
      list.push({
        icon: 'lucideScale', title: 'Payables above cash & bank', fact: `${formatWhole(s.payable)} vs ${formatWhole(liquid)}`,
        urgent: false, action: 'Balance sheet', link: '/app/accounts/reports/balance-sheet',
      });
    }
    if (s.todayVouchers === 0 && this.canPost()) {
      list.push({
        icon: 'lucideFileWarning', title: 'No vouchers today', fact: '0 posted', urgent: false,
        action: 'Post one', link: '/app/accounts/vouchers',
      });
    }
    return list;
  });
}
