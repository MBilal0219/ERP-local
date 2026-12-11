import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { DateRange, DateSpan, thisMonth } from '../../components/date-range/date-range';
import { AccountsApi } from '../../data-access/accounts.api';
import { TrialBalance } from '../../data-access/accounts.models';
import { formatAmount } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

/** /app/accounts/reports/trial-balance — at any depth of the chart. */
@Component({
  selector: 'app-trial-balance-page',
  imports: [NgScrollbar, HlmScrollAreaImports, 
    RouterLink, HlmButtonImports, HlmCardImports, HlmNativeSelectImports, HlmSkeletonImports, HlmTableImports, DateRange, EmptyState, LivePulse,
    PageHeader, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Trial balance" description="Opening, movement and closing of every account. Debits always equal credits.">
      <app-live-pulse [at]="updatedAt()" />
      @if (report.data(); as t) {
        <app-status-badge [variant]="t.isBalanced ? 'success' : 'danger'" [text]="t.isBalanced ? 'Balanced' : 'Not balanced'" />
      }
    </app-page-header>
    <div class="flex flex-wrap items-end gap-3">
      <app-date-range [(span)]="span" />
      <hlm-native-select selectId="tb-depth" [value]="depth()" (valueChange)="depth.set($any($event) ?? 'all')">
        <option hlmNativeSelectOption value="all">All levels</option>
        <option hlmNativeSelectOption value="accounts">Accounts only</option>
        @for (l of [1, 2, 3, 4]; track l) {
          <option hlmNativeSelectOption [value]="'' + l">Up to level {{ l }}</option>
        }
      </hlm-native-select>
    </div>
    @if (report.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the trial balance" [description]="message" />
    } @else if (report.data(); as t) {
      <section hlmCard class="py-0">
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh rowspan="2">Account</th>
                <th hlmTh colspan="2" class="text-center">Opening</th><th hlmTh colspan="2" class="text-center">Movement</th><th hlmTh colspan="2" class="text-center">Closing</th>
              </tr>
              <tr hlmTr>
                @for (h of ['Dr', 'Cr', 'Dr', 'Cr', 'Dr', 'Cr']; track $index) {
                  <th hlmTh class="text-end">{{ h }}</th>
                }
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (r of rows(); track r.id) {
                <tr hlmTr>
                  <td hlmTd [style.padding-inline-start.rem]="depth() === 'accounts' ? 0.5 : 0.5 + (r.level - 1) * 1.1" [class.font-medium]="!r.isPostable">
                    <a class="hover:underline" [routerLink]="['/app/accounts/transactions/ledger', r.id]" [queryParams]="span()">{{ r.name }}</a>
                    <span class="text-muted-foreground ms-1 text-xs">{{ r.code }}</span>
                  </td>
                  @for (v of cells(r); track $index) {
                    <td hlmTd class="text-end tabular-nums" [class.font-medium]="!r.isPostable">{{ v }}</td>
                  }
                </tr>
              } @empty {
                <tr hlmTr><td hlmTd colspan="7" class="text-muted-foreground py-8 text-center">No entries yet.</td></tr>
              }
            </tbody>
            <tfoot hlmTFoot>
              <tr hlmTr>
                <td hlmTd class="font-semibold">Total</td>
                @for (v of [t.openingDebit, t.openingCredit, t.debit, t.credit, t.closingDebit, t.closingCredit]; track $index) {
                  <td hlmTd class="text-end font-semibold tabular-nums">{{ amount(v) }}</td>
                }
              </tr>
            </tfoot>
          </table>
        </ng-scrollbar>
      </section>
    } @else {
      <div hlmSkeleton class="h-72 w-full" aria-busy="true"></div>
    }
  `,
})
export class TrialBalancePage {
  private readonly api = inject(AccountsApi);
  private readonly branch = inject(BranchStore).selected;

  protected readonly amount = formatAmount;
  protected readonly span = signal<DateSpan>(thisMonth());
  protected readonly depth = signal<string>('all');
  protected readonly report = new ResourceState<TrialBalance>();
  protected readonly rows = computed(() => {
    const depth = this.depth();
    const rows = this.report.data()?.rows ?? [];
    return depth === 'all' ? rows : depth === 'accounts' ? rows.filter((r) => r.isPostable) : rows.filter((r) => r.level <= Number(depth));
  });
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers, LiveTopics.accounts], () => this.report.refresh(this.request()));

  constructor() {
    effect(() => {
      this.branch();
      void this.report.refresh(this.request());
    });
  }

  protected cells(r: { opening: number; debit: number; credit: number; closing: number }): string[] {
    return [Math.max(r.opening, 0), Math.max(-r.opening, 0), r.debit, r.credit, Math.max(r.closing, 0), Math.max(-r.closing, 0)].map(formatAmount);
  }

  private request() {
    return this.api.trialBalance(this.span().from, this.span().to);
  }
}
