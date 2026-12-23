import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDownLeft, lucideArrowUpRight, lucideCalendarClock, lucideCircleAlert, lucideListChecks, lucideTriangleAlert } from '@ng-icons/lucide';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { Permissions } from '../../../../core/permissions/permissions';
import { BadgeCell, BadgeCellValue } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { allPages } from '../../../../shared/components/data-grid/list-export';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Pager } from '../../../../shared/components/pager/pager';
import { AppDatePipe, formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { ResourceState } from '../../../../shared/util/resource-state';
import { ClearCheques } from '../../components/clear-cheques/clear-cheques';
import { AccountsApi } from '../../data-access/accounts.api';
import { BouncedByParty, ChequeDirection, ChequeRegister, ChequeRow, ChequeStatus } from '../../data-access/accounts.models';
import { CHEQUE_STATUSES, chequeStatus, daysBetween, formatAmount, isChequePending, today } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

const PAGE_SIZE = 50;

type Card = 'inHand' | 'due' | 'overdue' | 'issued' | 'bounced';

/**
 * /app/accounts/cash-bank/cheques — module 04 cheque register. Cards: what is waiting and what needs action
 * (overdue = cheque date passed, still in hand). Clicking a card filters the list; waiting cheques list first, earliest first.
 */
@Component({
  selector: 'app-cheques-list-page',
  imports: [NgScrollbar, HlmScrollAreaImports, 
    NgIcon, HlmButtonImports, HlmCardImports, HlmInputImports, SelectImports, HlmSwitchImports, HlmTabsImports, HasPermissionDirective,
    HlmTableImports, AppDatePipe, ClearCheques, DataGrid, LivePulse, MoneyPipe, PageHeader, Pager,
  ],
  providers: [provideIcons({ lucideArrowDownLeft, lucideArrowUpRight, lucideCalendarClock, lucideCircleAlert, lucideListChecks, lucideTriangleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Cheques" description="Cheques received and issued, and where each one is now.">
      <app-live-pulse [at]="updatedAt()" />
      <ng-container *hasPermission="Permissions.Vouchers.Create">
        @if (!clearing()) {
          <button hlmBtn variant="outline" type="button" (click)="clearing.set(true)"><ng-icon name="lucideListChecks" /> Clear together</button>
        }
        <button hlmBtn variant="outline" type="button" (click)="create('issued')"><ng-icon name="lucideArrowUpRight" /> Issue cheque</button>
        <button hlmBtn type="button" (click)="create('received')"><ng-icon name="lucideArrowDownLeft" /> Receive cheque</button>
      </ng-container>
    </app-page-header>

    @if (register.data()?.summary; as s) {
      <div class="grid gap-3 sm:grid-cols-2 xl:grid-cols-5">
        @for (c of cards(); track c.key) {
          <button type="button" class="text-start" (click)="pickCard(c.key)" [attr.aria-pressed]="card() === c.key">
            <section hlmCard class="h-full gap-1 py-4 transition-colors" [class.ring-2]="card() === c.key" [class.ring-primary]="card() === c.key"
              [class.bg-primary/5]="card() === c.key">
              <div hlmCardContent class="flex flex-col gap-1">
                <span class="text-muted-foreground flex items-center gap-1.5 text-sm">
                  <ng-icon [name]="c.icon" [class]="c.alert ? 'text-destructive' : ''" />{{ c.label }}
                </span>
                <span class="text-xl font-semibold tabular-nums" [class.text-destructive]="c.alert">{{ c.amount | money }}</span>
                <span class="text-muted-foreground text-xs tabular-nums">{{ c.count }} {{ c.count === 1 ? 'cheque' : 'cheques' }}</span>
              </div>
            </section>
          </button>
        }
      </div>
    }

    @if (clearing()) {
      <app-clear-cheques (done)="cleared()" (closed)="clearing.set(false)" />
    }

    @if (card() === 'bounced' && bounced().length) {
      <section hlmCard class="py-0">
        <div hlmCardHeader class="pt-5"><h2 hlmCardTitle>Bounced by party</h2></div>
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr><th hlmTh>Party</th><th hlmTh>Which</th><th hlmTh class="text-end">Cheques</th><th hlmTh class="text-end">Amount</th><th hlmTh class="text-end">Last bounced</th></tr>
            </thead>
            <tbody hlmTBody>
              @for (b of bounced(); track b.accountId + b.direction) {
                <tr hlmTr>
                  <td hlmTd class="font-medium">{{ b.accountName }}<span class="text-muted-foreground ms-2 text-xs tabular-nums">{{ b.accountCode }}</span></td>
                  <td hlmTd class="text-muted-foreground">{{ b.direction === 'Received' ? 'Theirs, received' : 'Ours, issued' }}</td>
                  <td hlmTd class="text-end tabular-nums">{{ b.count }}</td>
                  <td hlmTd class="text-end tabular-nums">{{ b.amount | money: '' : false }}</td>
                  <td hlmTd class="text-end">{{ b.lastBounced | appDate }}</td>
                </tr>
              }
            </tbody>
          </table>
        </ng-scrollbar>
      </section>
    }

    <app-data-grid serverPaged [search]="false" [exportRows]="allRows" [rows]="register.data()?.page?.items ?? null" [columns]="columns" [loading]="register.loading()" [error]="register.error()"
      [rowId]="rowId" emptyTitle="No cheques here" (retry)="load()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Cheque no, bank, party…" aria-label="Search cheques"
          [value]="search()" (change)="search.set($any($event.target).value)" />
        <div hlmTabs [tab]="direction()" (tabActivated)="setDirection($any($event))">
          <div hlmTabsList aria-label="Direction">
            <button hlmTabsTrigger="">All</button>
            <button hlmTabsTrigger="Received">Received</button>
            <button hlmTabsTrigger="Issued">Issued</button>
          </div>
        </div>
        <app-select selectId="cheque-status" class="w-full sm:w-44" aria-label="Status" [value]="status()" (valueChange)="setStatus($any($event) ?? '')">
          <app-option value="">Any status</app-option>
          @for (s of statuses(); track s.status) {
            <app-option [value]="s.status">{{ s.label }}</app-option>
          }
        </app-select>
        <label class="flex h-9 items-center gap-2 text-sm">
          <hlm-switch [checked]="pending()" (checkedChange)="setPending($event)" aria-label="Waiting only" />
          Waiting only
        </label>
      </div>
    </app-data-grid>
    @if (register.data(); as d) {
      <app-pager [page]="page()" [pageSize]="pageSize" [total]="d.page.total" (pageChange)="page.set($event)" />
    }
  `,
})
export class ChequesListPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly branch = inject(BranchStore).selected;

  protected readonly Permissions = Permissions;
  protected readonly pageSize = PAGE_SIZE;
  protected readonly direction = signal<ChequeDirection | ''>('');
  protected readonly status = signal<ChequeStatus | ''>('');
  protected readonly pending = signal(true);
  protected readonly dueFrom = signal('');
  protected readonly dueTo = signal('');
  protected readonly search = signal('');
  protected readonly page = signal(1);
  protected readonly card = signal<Card | null>(null);
  protected readonly clearing = signal(false);
  protected readonly bounced = signal<BouncedByParty[]>([]);
  protected readonly register = new ResourceState<ChequeRegister>();
  protected readonly rowId = ({ data }: { data: ChequeRow }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.cheques], () => this.register.refresh(this.request()));

  protected readonly statuses = computed(() => {
    const d = this.direction();
    return CHEQUE_STATUSES.filter((s) =>
      d === 'Issued' ? !['InHand', 'Deposited', 'Endorsed'].includes(s.status) : d === 'Received' ? s.status !== 'Issued' : true);
  });

  protected readonly cards = computed(() => {
    const s = this.register.data()?.summary;
    if (!s) return [];
    return [
      { key: 'inHand' as const, label: 'Received, not cleared', icon: 'lucideArrowDownLeft', count: s.inHandCount, amount: s.inHandAmount, alert: false },
      { key: 'due' as const, label: 'Due in 7 days', icon: 'lucideCalendarClock', count: s.dueCount, amount: s.dueAmount, alert: false },
      { key: 'overdue' as const, label: 'Date passed, not deposited', icon: 'lucideTriangleAlert', count: s.overdueCount, amount: s.overdueAmount, alert: s.overdueCount > 0 },
      { key: 'issued' as const, label: 'Issued, not cleared', icon: 'lucideArrowUpRight', count: s.issuedCount, amount: s.issuedAmount, alert: false },
      { key: 'bounced' as const, label: 'Bounced', icon: 'lucideCircleAlert', count: s.bouncedCount, amount: s.bouncedAmount, alert: s.bouncedCount > 0 },
    ];
  });

  protected readonly columns: ColDef<ChequeRow>[] = [
    {
      headerName: 'Cheque date', colId: 'chequeDate', minWidth: 150, maxWidth: 170,
      valueGetter: ({ data }) => formatAppDate(data?.chequeDate),
      cellClass: ({ data }) => (data && isChequePending(data.status) && data.direction === 'Received' && data.chequeDate < today() ? 'text-destructive font-medium' : ''),
    },
    {
      headerName: '', colId: 'when', maxWidth: 130, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? this.when(data) : []),
    },
    { headerName: 'Cheque no', field: 'chequeNo', minWidth: 110, maxWidth: 140, cellClass: 'bidi-ltr tabular-nums' },
    { headerName: 'Party', field: 'accountName', minWidth: 180 },
    { headerName: 'Bank', colId: 'bank', minWidth: 140, valueGetter: ({ data }) => data?.bankName },
    {
      headerName: 'Amount', field: 'amount', type: 'numericColumn', minWidth: 130, cellClass: 'tabular-nums',
      valueFormatter: ({ value, data }) => `${data?.direction === 'Issued' ? '−' : ''}${formatAmount(value)}`,
    },
    {
      headerName: 'Status', colId: 'status', maxWidth: 150, cellRenderer: BadgeCell,
      valueGetter: ({ data }): BadgeCellValue[] => (data ? [{ text: chequeStatus(data.status).label, variant: chequeStatus(data.status).variant }] : []),
    },
    { headerName: 'Voucher', field: 'voucherNo', minWidth: 150, cellClass: 'bidi-ltr' },
    { headerName: 'Branch', field: 'branchName', minWidth: 120 },
  ];

  constructor() {
    effect(() => {   // a changed filter starts on the first page
      this.direction();
      this.status();
      this.pending();
      this.dueFrom();
      this.dueTo();
      this.search();
      this.branch();
      untracked(() => this.page.set(1));
    });
    effect(() => {
      this.branch();
      void this.register.refresh(this.request());
    });
  }

  protected cleared(): void {
    this.clearing.set(false);
    void this.register.refresh(this.request());
  }

  protected load(): Promise<void> {
    return this.register.load(this.request());
  }

  protected create(direction: 'received' | 'issued'): void {
    void this.router.navigate(['/app/accounts/cash-bank/cheques/new', direction]);
  }

  protected open(c: ChequeRow): void {
    void this.router.navigate(['/app/accounts/cash-bank/cheques', c.id]);
  }

  protected setDirection(d: ChequeDirection | ''): void {
    this.card.set(null);
    this.direction.set(d);
    if (this.status() && !this.statuses().some((s) => s.status === this.status())) this.status.set('');
  }

  protected setStatus(s: ChequeStatus | ''): void {
    this.card.set(null);
    this.status.set(s);
    if (s && !isChequePending(s)) this.pending.set(false);
  }

  protected setPending(on: boolean): void {
    this.card.set(null);
    this.pending.set(on);
  }

  /** A card filters the list to exactly what it counts; clicking it again clears the filter. */
  protected pickCard(key: Card): void {
    const again = this.card() === key;
    if (!again && key === 'bounced') {
      void firstValueFrom(this.api.bouncedByParty()).then((rows) => this.bounced.set(rows)).catch(() => this.bounced.set([]));
    }
    const t = today();
    this.card.set(again ? null : key);
    this.status.set(!again && key === 'bounced' ? 'Bounced' : !again && key === 'issued' ? 'Issued' : '');
    this.direction.set(again ? '' : key === 'issued' ? 'Issued' : key === 'bounced' ? '' : 'Received');
    this.pending.set(again || key !== 'bounced');
    this.dueFrom.set(!again && key === 'due' ? t : '');
    this.dueTo.set(!again && key === 'due' ? addDays(t, 7) : !again && key === 'overdue' ? addDays(t, -1) : '');
  }

  /** "in 3 days", "today", "5 days late" — for cheques still waiting only. */
  private when(c: ChequeRow): BadgeCellValue[] {
    if (!isChequePending(c.status)) return [];
    const days = daysBetween(today(), c.chequeDate);
    if (days === 0) return [{ text: 'Today', variant: 'warning' }];
    if (days > 0) return [{ text: days === 1 ? 'Tomorrow' : `In ${days} days`, variant: days <= 7 ? 'warning' : 'neutral' }];
    return c.direction === 'Received' ? [{ text: `${-days} ${days === -1 ? 'day' : 'days'} late`, variant: 'danger' }] : [];
  }

  /** Export: every cheque of these filters, not only this page. */
  protected readonly allRows = () => allPages((page, pageSize) => this.request(page, pageSize).pipe(map((r) => r.page)));

  private request(page = this.page(), pageSize = PAGE_SIZE) {
    return this.api.cheques({
      direction: this.direction(), status: this.status(), pending: this.pending(), dueFrom: this.dueFrom(), dueTo: this.dueTo(),
      search: this.search().trim(), page, pageSize,
    });
  }
}

function addDays(date: string, days: number): string {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}
