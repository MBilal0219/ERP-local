import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { PrintActions } from '../../../../shared/components/print-actions/print-actions';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountSelect } from '../../components/account-select/account-select';
import { DateRange, DateSpan, thisMonth } from '../../components/date-range/date-range';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountOption, Ledger } from '../../data-access/accounts.models';
import { formatAmount, formatSide } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

/** /app/accounts/transactions/ledger/:accountId?from&to — one account, or everything under a group, with a running balance. */
@Component({
  selector: 'app-ledger-page',
  imports: [NgScrollbar, HlmScrollAreaImports, 
    RouterLink, HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmTableImports, AccountSelect, AppDatePipe, DateRange, EmptyState, LivePulse, PageHeader, PrintActions,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header [title]="ledger.data()?.name ?? 'Ledger'" [description]="subtitle()">
      <app-live-pulse [at]="updatedAt()" />
      @if (accountId(); as id) {
        <app-print-actions [target]="{ doc: 'ledger', accountId: id, from: span().from, to: span().to }"
          [fileName]="'Ledger ' + (ledger.data()?.name ?? '') + ' ' + span().from + ' to ' + span().to" />
      }
    </app-page-header>
    <div class="flex flex-wrap items-end gap-3">
      <div class="w-full sm:w-80">
        <app-account-select inputId="ledger-account" [options]="options()" [value]="accountId() ?? null" (valueChange)="pick($event)" />
      </div>
      <app-date-range [span]="span()" (spanChange)="setSpan($event)" />
    </div>
    @if (!accountId()) {
      <app-empty-state title="Choose an account" description="Pick an account above, or open one from the chart of accounts." />
    } @else if (ledger.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the ledger" [description]="message" />
    } @else if (ledger.data(); as l) {
      <section hlmCard class="py-0">
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh>Date</th><th hlmTh>Voucher</th><th hlmTh>Particulars</th>
                <th hlmTh class="text-end">Debit</th><th hlmTh class="text-end">Credit</th><th hlmTh class="text-end">Balance</th>
              </tr>
            </thead>
            <tbody hlmTBody>
              <tr hlmTr>
                <td hlmTd>{{ l.from | appDate }}</td><td hlmTd></td><td hlmTd class="font-medium">Opening balance</td><td hlmTd></td><td hlmTd></td>
                <td hlmTd class="text-end font-medium whitespace-nowrap tabular-nums">{{ side(l.opening) }}</td>
              </tr>
              @for (r of l.rows; track $index) {
                <tr hlmTr [class.text-muted-foreground]="r.isReversed">
                  <td hlmTd class="whitespace-nowrap">{{ r.date | appDate }}</td>
                  <td hlmTd class="whitespace-nowrap"><a class="underline" [routerLink]="['/app/accounts/transactions/vouchers', r.entryId]">{{ r.voucherNo }}</a></td>
                  <td hlmTd class="min-w-52 whitespace-normal">
                    {{ l.isGroup ? r.accountName + ' — ' : '' }}{{ r.against }}
                    @if (r.narration || r.reference) {
                      <span class="text-muted-foreground block text-xs">{{ r.narration }}{{ r.reference ? ' · Ref ' + r.reference : '' }}</span>
                    }
                  </td>
                  <td hlmTd class="text-end tabular-nums">{{ amount(r.debit) }}</td>
                  <td hlmTd class="text-end tabular-nums">{{ amount(r.credit) }}</td>
                  <td hlmTd class="text-end whitespace-nowrap tabular-nums">{{ side(r.balance) }}</td>
                </tr>
              }
            </tbody>
            <tfoot hlmTFoot>
              <tr hlmTr>
                <td hlmTd colspan="3" class="font-semibold">Closing balance</td>
                <td hlmTd class="text-end font-semibold tabular-nums">{{ amount(l.debit) }}</td>
                <td hlmTd class="text-end font-semibold tabular-nums">{{ amount(l.credit) }}</td>
                <td hlmTd class="text-end font-semibold whitespace-nowrap tabular-nums">{{ side(l.closing) }}</td>
              </tr>
            </tfoot>
          </table>
        </ng-scrollbar>
      </section>
      @if (l.isTruncated) {
        <p class="text-muted-foreground text-sm">Only the first {{ l.rows.length }} entries are shown. Choose a shorter period to see the rest; totals are complete.</p>
      }
    } @else {
      <div hlmSkeleton class="h-72 w-full" aria-busy="true"></div>
    }
  `,
})
export class LedgerPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly branch = inject(BranchStore).selected;

  readonly accountId = input<string | undefined>(undefined);
  readonly from = input<string | undefined>(undefined);
  readonly to = input<string | undefined>(undefined);

  protected readonly amount = formatAmount;
  protected readonly side = formatSide;
  protected readonly options = signal<AccountOption[]>([]);
  protected readonly ledger = new ResourceState<Ledger>();
  /** The URL holds the period, so a ledger can be bookmarked and Back works. */
  protected readonly span = computed<DateSpan>(() => {
    const [from, to] = [this.from(), this.to()];
    return from && to && from <= to ? { from, to } : thisMonth();
  });
  protected readonly subtitle = computed(() => {
    const l = this.ledger.data();
    return l ? `${l.code} · ${l.path}` : 'Every entry of an account with a running balance.';
  });
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers, LiveTopics.accounts], () => {
    const id = this.accountId();
    return id ? this.ledger.refresh(this.api.ledger(id, this.span().from, this.span().to)) : undefined;
  });

  constructor() {
    void firstValueFrom(this.api.options()).then((o) => this.options.set(o), () => undefined);
    effect(() => {
      const id = this.accountId();
      const { from, to } = this.span();
      this.branch();
      untracked(() => {
        if (this.ledger.data()?.accountId !== id) this.ledger.data.set(null);
        if (id) void this.ledger.load(this.api.ledger(id, from, to));
      });
    });
  }

  protected pick(id: string | null): void {
    if (id) void this.router.navigate(['/app/accounts/transactions/ledger', id], { queryParams: this.span() });
  }

  protected setSpan(span: DateSpan): void {
    const id = this.accountId();
    void this.router.navigate(id ? ['/app/accounts/transactions/ledger', id] : ['/app/accounts/transactions/ledger'], { queryParams: span });
  }
}
