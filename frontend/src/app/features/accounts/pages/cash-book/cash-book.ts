import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDownLeft, lucideArrowUpRight, lucideHistory, lucidePrinter, lucideWallet } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { printTable } from '../../../../shared/util/export';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { DateRange, DateSpan, thisMonth } from '../../components/date-range/date-range';
import { AccountsApi } from '../../data-access/accounts.api';
import { CashBook } from '../../data-access/accounts.models';
import { formatAmount, formatSide, voucherLabel } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

type Kind = 'Cash' | 'Bank';

/**
 * /app/accounts/cash-bank/book — module 04 cash book and bank book (as eas-accounts' daily cash report): opening,
 * receipts, payments and closing, then day by day with who the money came from or went to and the running balance.
 * ?kind=Bank&account=<id> opens one account.
 */
@Component({
  selector: 'app-cash-book-page',
  imports: [AnimateIcon, NgScrollbar, HlmScrollAreaImports, 
    RouterLink, NgIcon, HlmButtonImports, HlmCardImports, SelectImports, HlmSkeletonImports, HlmTableImports, HlmTabsImports,
    AppDatePipe, DateRange, EmptyState, LivePulse, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowDownLeft, lucideArrowUpRight, lucideHistory, lucidePrinter, lucideWallet })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header [title]="kind() === 'Cash' ? 'Cash book' : 'Bank book'" description="Opening, what came in and went out each day, and closing.">
      <app-live-pulse [at]="updatedAt()" />
      <button hlmBtn variant="outline" type="button" [disabled]="!book.data()?.days?.length" (click)="print()"><ng-icon animate name="lucidePrinter" /> Print</button>
    </app-page-header>

    <div class="flex flex-wrap items-end gap-3">
      <div hlmTabs [tab]="kind()" (tabActivated)="setKind($any($event))">
        <div hlmTabsList aria-label="Book">
          <button hlmTabsTrigger="Cash">Cash book</button>
          <button hlmTabsTrigger="Bank">Bank book</button>
        </div>
      </div>
      <app-select selectId="book-account" [value]="accountId()" (valueChange)="accountId.set($any($event) ?? '')">
        <app-option value="">{{ kind() === 'Cash' ? 'All cash accounts' : 'All bank accounts' }}</app-option>
        @for (a of book.data()?.accounts ?? []; track a.id) {
          <app-option [value]="a.id">{{ a.name }}</app-option>
        }
      </app-select>
      <app-date-range [(span)]="span" />
    </div>

    @if (book.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the book" [description]="message">
        <button hlmBtn variant="outline" type="button" (click)="load()">Try again</button>
      </app-empty-state>
    } @else if (book.data(); as b) {
      <div class="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        @for (k of cards(); track k.label) {
          <section hlmCard class="gap-1 py-4">
            <div hlmCardContent class="flex flex-col gap-1">
              <span class="text-muted-foreground flex items-center gap-1.5 text-sm"><ng-icon [name]="k.icon" />{{ k.label }}</span>
              <span class="text-xl font-semibold tabular-nums">{{ k.value }}</span>
            </div>
          </section>
        }
      </div>

      @if (b.isTruncated) {
        <p class="text-muted-foreground text-sm">Showing the first 5,000 entries. Choose a shorter period to see the rest.</p>
      }

      <section hlmCard class="py-0">
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh>Voucher</th>
                @if (!b.accountId) {
                  <th hlmTh class="hidden lg:table-cell">{{ b.kind === 'Cash' ? 'Cash account' : 'Bank account' }}</th>
                }
                <th hlmTh>From / to</th>
                <th hlmTh class="hidden md:table-cell">Narration</th>
                <th hlmTh class="text-end">Receipt</th>
                <th hlmTh class="text-end">Payment</th>
                <th hlmTh class="text-end">Balance</th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (d of b.days; track d.date) {
                <tr hlmTr class="bg-muted/50 hover:bg-muted/50">
                  <td hlmTd [attr.colspan]="b.accountId ? 3 : 4" class="font-medium">
                    {{ d.date | appDate }}
                    <span class="text-muted-foreground ms-2 text-xs font-normal">Opening {{ side(d.opening) }}</span>
                  </td>
                  <td hlmTd class="text-end font-medium tabular-nums">{{ amount(d.receipts) }}</td>
                  <td hlmTd class="text-end font-medium tabular-nums">{{ amount(d.payments) }}</td>
                  <td hlmTd class="text-end font-medium whitespace-nowrap tabular-nums">{{ side(d.closing) }}</td>
                </tr>
                @for (l of d.lines; track $index) {
                  <tr hlmTr>
                    <td hlmTd class="whitespace-nowrap">
                      <a class="bidi-ltr hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', l.entryId]">{{ l.voucherNo }}</a>
                      <span class="text-muted-foreground block text-xs">{{ label(l.voucherType) }}</span>
                    </td>
                    @if (!b.accountId) {
                      <td hlmTd class="hidden lg:table-cell">{{ l.accountName }}</td>
                    }
                    <td hlmTd>
                      <span class="flex flex-wrap items-center gap-2">{{ l.against || '—' }}
                        @if (l.isReversed) {
                          <app-status-badge variant="warning" text="Reversed" />
                        }
                      </span>
                    </td>
                    <td hlmTd class="text-muted-foreground hidden max-w-80 truncate md:table-cell" [title]="l.narration ?? ''">{{ l.narration }}</td>
                    <td hlmTd class="text-end tabular-nums">{{ amount(l.receipt) }}</td>
                    <td hlmTd class="text-end tabular-nums">{{ amount(l.payment) }}</td>
                    <td hlmTd class="text-muted-foreground text-end whitespace-nowrap tabular-nums">{{ side(l.balance) }}</td>
                  </tr>
                }
              } @empty {
                <tr hlmTr><td hlmTd colspan="7" class="text-muted-foreground py-8 text-center">Nothing came in or went out in this period.</td></tr>
              }
            </tbody>
          </table>
        </ng-scrollbar>
      </section>
    } @else {
      <div hlmSkeleton class="h-24 w-full" aria-busy="true"></div>
      <div hlmSkeleton class="h-72 w-full"></div>
    }
  `,
})
export class CashBookPage {
  private readonly api = inject(AccountsApi);
  private readonly branch = inject(BranchStore).selected;

  /** Query params: ?kind=Bank&account=<id>. */
  readonly kindParam = input<string | undefined>(undefined, { alias: 'kind' });
  readonly accountParam = input<string | undefined>(undefined, { alias: 'account' });

  protected readonly kind = signal<Kind>('Cash');
  protected readonly accountId = signal('');
  protected readonly span = signal<DateSpan>(thisMonth());
  protected readonly book = new ResourceState<CashBook>();
  protected readonly amount = formatAmount;
  protected readonly side = formatSide;
  protected readonly label = voucherLabel;
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers], () => this.book.refresh(this.request()));

  protected readonly cards = computed(() => {
    const b = this.book.data();
    if (!b) return [];
    return [
      { label: 'Opening', icon: 'lucideHistory', value: formatSide(b.opening) },
      { label: 'Received', icon: 'lucideArrowDownLeft', value: formatAmount(b.receipts) || '—' },
      { label: 'Paid', icon: 'lucideArrowUpRight', value: formatAmount(b.payments) || '—' },
      { label: 'Closing', icon: 'lucideWallet', value: formatSide(b.closing) },
    ];
  });

  constructor() {
    effect(() => {
      const kind = this.kindParam() === 'Bank' ? 'Bank' : 'Cash';
      const account = this.accountParam() ?? '';
      untracked(() => {
        this.kind.set(kind);
        this.accountId.set(account);
      });
    });
    effect(() => {
      this.branch();
      this.kind();
      this.accountId();
      this.span();
      untracked(() => void this.book.load(this.request()));
    });
  }

  protected setKind(kind: Kind): void {
    if (kind === this.kind()) return;
    this.accountId.set('');
    this.kind.set(kind);
  }

  /** The book as a printable table: a line per day (opening and closing), then its vouchers. */
  protected print(): void {
    const b = this.book.data();
    if (!b) return;
    const account = b.accounts.find((a) => a.id === b.accountId)?.name ?? (b.kind === 'Cash' ? 'All cash accounts' : 'All bank accounts');
    const rows = b.days.flatMap((d) => [
      [formatAppDate(d.date), `Opening ${formatSide(d.opening)}`, '', '', '', formatAmount(d.receipts), formatAmount(d.payments), formatSide(d.closing)],
      ...d.lines.map((l) => ['', l.voucherNo, l.accountName, l.against, l.narration ?? '', formatAmount(l.receipt), formatAmount(l.payment), formatSide(l.balance)]),
    ]);
    printTable(`${b.kind === 'Cash' ? 'Cash book' : 'Bank book'} · ${account}`,
      `${formatAppDate(b.from)} to ${formatAppDate(b.to)} · Opening ${formatSide(b.opening)} · Received ${formatAmount(b.receipts) || '0'} · Paid ${formatAmount(b.payments) || '0'} · Closing ${formatSide(b.closing)}`,
      ['Date', 'Voucher', 'Account', 'From / to', 'Narration', 'Receipt', 'Payment', 'Balance'], rows, [5, 6, 7]);
  }

  protected load(): Promise<void> {
    return this.book.load(this.request());
  }

  private request() {
    return this.api.cashBook(this.kind(), this.accountId() || null, this.span().from, this.span().to);
  }
}
