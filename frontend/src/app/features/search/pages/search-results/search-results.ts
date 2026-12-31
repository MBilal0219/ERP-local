import { ChangeDetectionStrategy, Component, computed, effect, inject, input, linkedSignal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowRight, lucideBanknote, lucideBookOpen, lucideBoxes, lucideCalendarDays, lucideClipboardList, lucideClock, lucideFilePen,
  lucideHistory, lucidePackage, lucideReceipt, lucideSearch, lucideShoppingCart, lucideUndo2, lucideUserCheck, lucideUsers, lucideX, lucideZap,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { NgScrollbar } from 'ngx-scrollbar';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { StatusBadge, StatusVariant } from '../../../../shared/components/status-badge/status-badge';
import { TableSkeleton } from '../../../../shared/components/table-skeleton/table-skeleton';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { QUICK_SEARCHES, QuickSearch } from '../../data-access/quick-searches';
import { RecentRecord, RecentRecords } from '../../data-access/recent-records';
import { SearchNavigator } from '../../data-access/search-navigator';
import {
  hasFilters, SEARCH_KINDS, SEARCH_MIN, SearchApi, SearchDue, SearchFilters, SearchGroup, SearchHit, SearchKind, SearchResult, SearchStatus,
} from '../../data-access/search.api';

/** How many of one kind its own tab lists; past that it asks for a closer search. */
const KIND_TAKE = 200;
/** How many of each kind the All tab shows before "View all". */
const ALL_TAKE = 5;

const VARIANTS: Record<string, StatusVariant> = {
  Posted: 'success', Cleared: 'success', Active: 'success', Open: 'info', InHand: 'info', Deposited: 'info', Issued: 'info', Draft: 'warning',
  Cancelled: 'danger', Reversed: 'danger', Bounced: 'danger',
};
const words = (s: string) => s.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/ ([A-Z])/g, (_, c: string) => ` ${c.toLowerCase()}`);
const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/** Date presets: [from, to] worked out from today. */
function range(preset: string): [string, string] | null {
  const now = new Date(`${today()}T00:00:00`);
  const y = now.getFullYear(), m = now.getMonth();
  switch (preset) {
    case 'today': return [iso(now), iso(now)];
    case 'week': { const s = new Date(now); s.setDate(now.getDate() - ((now.getDay() + 6) % 7)); return [iso(s), iso(now)]; }
    case 'month': return [iso(new Date(y, m, 1)), iso(now)];
    case 'last': return [iso(new Date(y, m - 1, 1)), iso(new Date(y, m, 0))];
    case 'year': return [iso(new Date(y, 0, 1)), iso(now)];
    default: return null;
  }
}
const DATE_PRESETS = [
  { value: 'today', label: 'Today' }, { value: 'week', label: 'This week' }, { value: 'month', label: 'This month' },
  { value: 'last', label: 'Last month' }, { value: 'year', label: 'This year' }, { value: 'custom', label: 'Pick dates…' },
];
const AMOUNTS: { value: string; label: string; min?: number; max?: number }[] = [
  { value: 'u10k', label: 'Under 10K', max: 10_000 }, { value: '10k', label: '10K – 100K', min: 10_000, max: 100_000 },
  { value: '100k', label: '100K – 1M', min: 100_000, max: 1_000_000 }, { value: '1m', label: 'Over 1M', min: 1_000_000 },
];
const num = (v: string | undefined) => (v === undefined || v === '' || isNaN(Number(v)) ? undefined : Number(v));

type Row = SearchHit & { kind: SearchKind };

/**
 * /app/search — every record that matches, by kind: type a number, name, phone or SKU, and/or narrow by date, status,
 * what is owed, amount and who made it. All of it lives in the URL (?q=&kind=&from=&to=&status=&due=&mine=&min=&max=).
 * The All tab shows a few of each kind; a kind's tab lists them all in the shared grid.
 */
@Component({
  selector: 'app-search-results-page',
  imports: [
    NgIcon, NgScrollbar, HlmButtonImports, HlmInputImports, HlmScrollAreaImports, HlmSwitchImports, HlmTableImports, HlmTabsImports, SelectImports,
    DataGrid, AppDatePicker, EmptyState, PageHeader, StatusBadge, TableSkeleton, AppDatePipe, MoneyPipe,
  ],
  providers: [provideIcons({
    lucideSearch, lucideX, lucideArrowRight, lucideZap, lucideHistory, lucideReceipt, lucideShoppingCart, lucideClipboardList, lucideBoxes,
    lucideBookOpen, lucideBanknote, lucideUsers, lucidePackage, lucideClock, lucideCalendarDays, lucideFilePen, lucideUserCheck, lucideUndo2,
  })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col gap-5">
      <app-page-header title="Search" [description]="description()" />

      <section class="bg-card flex flex-col gap-4 rounded-xl border p-4 shadow-xs">
        <form class="flex gap-2" (submit)="$event.preventDefault(); submit()">
          <div class="relative min-w-0 flex-1">
            <ng-icon name="lucideSearch" class="text-muted-foreground pointer-events-none absolute start-3 top-1/2 -translate-y-1/2" />
            <input hlmInput type="search" class="h-10 w-full ps-9" placeholder="Bill number, party, phone, SKU or barcode…" aria-label="Search records"
              data-testid="search-page-input" [value]="text()" (input)="text.set($any($event.target).value)" />
          </div>
          <button hlmBtn type="submit" class="h-10 px-5">Search</button>
        </form>

        <div class="flex flex-wrap items-center gap-2" data-testid="search-filters">
          <app-select selectId="search-date" size="sm" class="w-40" aria-label="Date" [value]="datePreset()" (valueChange)="setDate($event)">
            <app-option value="">Any date</app-option>
            @for (p of datePresets; track p.value) {
              <app-option [value]="p.value">{{ p.label }}</app-option>
            }
          </app-select>
          @if (datePreset() === 'custom') {
            <app-date-picker class="w-36" [value]="from() ?? ''" (valueChange)="apply({ from: $event || undefined })" />
            <span class="text-muted-foreground text-sm">to</span>
            <app-date-picker class="w-36" [value]="to() ?? ''" (valueChange)="apply({ to: $event || undefined })" />
          }
          <app-select selectId="search-status" size="sm" class="w-36" aria-label="Status" [value]="status() ?? ''" (valueChange)="apply({ status: $event || undefined })">
            <app-option value="">Any status</app-option>
            <app-option value="Draft">Draft</app-option>
            <app-option value="Posted">Posted</app-option>
            <app-option value="Cancelled">Cancelled</app-option>
          </app-select>
          <app-select selectId="search-due" size="sm" class="w-36" aria-label="Payment" [value]="due() ?? ''" (valueChange)="apply({ due: $event || undefined })">
            <app-option value="">Paid or not</app-option>
            <app-option value="Unpaid">Unpaid</app-option>
            <app-option value="Overdue">Overdue</app-option>
          </app-select>
          <app-select selectId="search-amount" size="sm" class="w-36" aria-label="Amount" [value]="amount()" (valueChange)="setAmount($event)">
            <app-option value="">Any amount</app-option>
            @for (a of amounts; track a.value) {
              <app-option [value]="a.value">{{ a.label }}</app-option>
            }
          </app-select>
          <label class="flex h-8 items-center gap-2 px-1 text-sm">
            <hlm-switch [checked]="mine() === 'true'" (checkedChange)="apply({ mine: $event || undefined })" aria-label="Made by me" />
            Made by me
          </label>
          @if (filtered()) {
            <button hlmBtn variant="ghost" size="sm" type="button" class="text-muted-foreground" (click)="clearFilters()" data-testid="search-clear">
              <ng-icon name="lucideX" /> Clear filters
            </button>
          }
        </div>

        <div class="flex flex-wrap items-center gap-2 border-t pt-3">
          <span class="text-muted-foreground me-1 flex items-center gap-1.5 text-xs font-medium"><ng-icon name="lucideZap" size="14" /> Quick</span>
          @for (s of quick; track s.label) {
            <button hlmBtn variant="outline" size="sm" type="button" class="rounded-full" (click)="pickQuick(s)">
              <ng-icon [name]="s.icon" [class]="s.tone.split(' ')[1]" /> {{ s.label }}
            </button>
          }
        </div>
      </section>

      @if (!started()) {
        <section class="flex flex-col gap-3">
          @if (recent.items().length) {
            <h2 class="text-muted-foreground flex items-center gap-2 text-sm font-medium"><ng-icon name="lucideHistory" size="16" /> Recently opened</h2>
            <div class="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
              @for (r of recent.items(); track r.link) {
                <button type="button" class="bg-card hover:bg-accent flex min-w-0 items-center gap-3 rounded-xl border p-3 text-start transition-colors"
                  (click)="openRecent(r)">
                  <span class="flex size-9 shrink-0 items-center justify-center rounded-lg" [class]="kinds[r.kind].tone"><ng-icon [name]="kinds[r.kind].icon" /></span>
                  <span class="flex min-w-0 flex-col">
                    <span class="bidi-ltr truncate text-sm font-medium">{{ r.title }}</span>
                    <span class="text-muted-foreground truncate text-xs">{{ kinds[r.kind].label }}{{ r.subtitle ? ' · ' + r.subtitle : '' }}</span>
                  </span>
                </button>
              }
            </div>
          } @else {
            <app-empty-state icon="lucideSearchX" title="Search for anything" description="A bill number, a party’s name or phone, a SKU or a barcode; or pick a quick search above." />
          }
        </section>
      } @else {
        @if (groups().length > 1) {
          <div hlmTabs [tab]="kind() ?? ''" (tabActivated)="apply({ kind: $any($event) || undefined })">
            <ng-scrollbar hlm orientation="horizontal" class="min-w-0">
              <div hlmTabsList aria-label="Kind of record">
                <button hlmTabsTrigger="">All <span class="text-muted-foreground ms-1 tabular-nums">{{ total() }}</span></button>
                @for (g of groups(); track g.kind) {
                  <button [hlmTabsTrigger]="g.kind" [attr.data-testid]="'search-tab-' + g.kind">
                    {{ g.label }} <span class="text-muted-foreground ms-1 tabular-nums">{{ g.count }}</span>
                  </button>
                }
              </div>
            </ng-scrollbar>
          </div>
        }

        @if (kind(); as k) {
          <app-data-grid [search]="false" [selectable]="false" [rows]="kindRows()" [columns]="kindColumns()" [loading]="one.loading()" [error]="one.error()"
            [rowId]="rowId" [pageSize]="25" [exportTitle]="kinds[k].label + ' · search'" [emptyTitle]="'No ' + kinds[k].label.toLowerCase() + ' match'"
            (retry)="load()" (rowClicked)="open($event)">
            @if (cut(); as note) {
              <span gridSummary data-testid="search-cut">{{ note }}</span>
            }
          </app-data-grid>
        } @else if (all.loading() && !all.data()) {
          <app-table-skeleton [rows]="8" [headers]="['Number', 'Type', 'Party', 'Date', 'Amount', 'Status']" />
        } @else if (all.error(); as error) {
          <app-empty-state icon="lucideCircleAlert" title="Search failed" [description]="error" />
        } @else if (!groups().length) {
          <app-empty-state icon="lucideSearchX" [title]="'Nothing found' + (term() ? ' for “' + term() + '”' : '')"
            description="Try fewer words, part of the number, or clear a filter." />
        } @else {
          @for (g of groups(); track g.kind) {
            <section class="bg-card overflow-hidden rounded-xl border shadow-xs" [attr.data-testid]="'search-group-' + g.kind">
              <header class="flex items-center gap-3 border-b px-4 py-3">
                <span class="flex size-8 items-center justify-center rounded-lg" [class]="kinds[g.kind].tone"><ng-icon [name]="kinds[g.kind].icon" /></span>
                <h2 class="text-sm font-semibold">{{ g.label }}</h2>
                <span class="bg-muted text-muted-foreground rounded-full px-2 py-0.5 text-xs font-medium tabular-nums">{{ g.count }}</span>
                @if (g.count > g.hits.length) {
                  <button hlmBtn variant="ghost" size="sm" type="button" class="ms-auto" (click)="apply({ kind: g.kind })">
                    View all {{ g.count }} <ng-icon name="lucideArrowRight" />
                  </button>
                }
              </header>
              <ng-scrollbar hlm orientation="horizontal" class="min-w-0">
                <table hlmTable class="min-w-[720px] table-fixed">
                  <colgroup>
                    <col class="w-[20%]" /><col class="w-[12%]" /><col class="w-[30%]" /><col class="w-[12%]" /><col class="w-[13%]" /><col class="w-[13%]" />
                  </colgroup>
                  <thead hlmTHead>
                    <tr hlmTr>
                      <th hlmTh>{{ dated(g.kind) ? 'Number' : 'Name' }}</th>
                      <th hlmTh>Type</th>
                      <th hlmTh [attr.colspan]="dated(g.kind) ? 1 : 3">{{ kinds[g.kind].party }}</th>
                      @if (dated(g.kind)) {
                        <th hlmTh>Date</th>
                        <th hlmTh class="text-end">Amount</th>
                      }
                      <th hlmTh>Status</th>
                    </tr>
                  </thead>
                  <tbody hlmTBody>
                    @for (h of g.hits; track h.link) {
                      <tr hlmTr class="cursor-pointer" tabindex="0" (click)="open({ ...h, kind: g.kind })" (keydown.enter)="open({ ...h, kind: g.kind })">
                        <td hlmTd class="bidi-ltr truncate font-medium">{{ h.title }}</td>
                        <td hlmTd class="text-muted-foreground truncate">{{ h.type ? words(h.type) : '' }}</td>
                        <td hlmTd class="truncate" [attr.colspan]="dated(g.kind) ? 1 : 3" [title]="h.subtitle ?? ''">{{ h.subtitle || '—' }}</td>
                        @if (dated(g.kind)) {
                          <td hlmTd class="tabular-nums">{{ h.date | appDate }}</td>
                          <td hlmTd class="bidi-ltr text-end tabular-nums">{{ h.amount === null ? '—' : (h.amount | money: '' : false) }}</td>
                        }
                        <td hlmTd>
                          @if (h.status) {
                            <app-status-badge [text]="words(h.status)" [variant]="variant(h.status)" />
                          }
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </ng-scrollbar>
            </section>
          }
        }
      }
    </div>
  `,
})
export class SearchResultsPage {
  private readonly api = inject(SearchApi);
  private readonly router = inject(Router);
  private readonly navigator = inject(SearchNavigator);
  protected readonly recent = inject(RecentRecords);

  // From the URL.
  readonly q = input<string | undefined>();
  readonly kind = input<SearchKind | undefined>();
  readonly from = input<string | undefined>();
  readonly to = input<string | undefined>();
  readonly status = input<SearchStatus | undefined>();
  readonly due = input<SearchDue | undefined>();
  readonly mine = input<string | undefined>();
  readonly min = input<string | undefined>();
  readonly max = input<string | undefined>();

  protected readonly kinds = SEARCH_KINDS;
  protected readonly quick = QUICK_SEARCHES;
  protected readonly datePresets = DATE_PRESETS;
  protected readonly amounts = AMOUNTS;
  protected readonly words = words;
  protected readonly text = linkedSignal(() => this.q() ?? '');
  protected readonly term = computed(() => (this.q() ?? '').trim());

  /** Everything but the kind: the All tab and the tab counts use these. */
  private readonly filters = computed<SearchFilters>(() => ({
    from: this.from() || undefined, to: this.to() || undefined, status: this.status() || undefined, due: this.due() || undefined,
    mine: this.mine() === 'true' || undefined, min: num(this.min()), max: num(this.max()),
  }));
  protected readonly filtered = computed(() => hasFilters(this.filters()));
  protected readonly started = computed(() => this.term().length >= SEARCH_MIN || this.filtered());

  protected readonly datePreset = computed(() => {
    const [f, t] = [this.from(), this.to()];
    if (!f && !t) return '';
    return DATE_PRESETS.find((p) => { const r = range(p.value); return r && r[0] === f && r[1] === t; })?.value ?? 'custom';
  });
  protected readonly amount = computed(() => {
    const [lo, hi] = [num(this.min()), num(this.max())];
    if (lo === undefined && hi === undefined) return '';
    return AMOUNTS.find((a) => a.min === lo && a.max === hi)?.value ?? '';
  });

  protected readonly all = new ResourceState<SearchResult>();
  protected readonly one = new ResourceState<SearchResult>();
  protected readonly groups = computed(() => this.all.data()?.groups ?? []);
  protected readonly total = computed(() => this.groups().reduce((s, g) => s + g.count, 0));
  private readonly kindGroup = computed<SearchGroup | undefined>(() => this.one.data()?.groups.find((g) => g.kind === this.kind()));
  protected readonly kindRows = computed<Row[] | null>(() => {
    if (!this.one.data()) return null;
    const k = this.kind()!;
    return (this.kindGroup()?.hits ?? []).map((h) => ({ ...h, kind: k }));
  });
  protected readonly cut = computed(() => {
    const g = this.kindGroup();
    return g && g.count > g.hits.length ? `Showing the latest ${g.hits.length} of ${g.count}: type more or add a filter to narrow it down.` : null;
  });

  protected readonly description = computed(() => {
    if (!this.started()) return 'Find any bill, voucher, cheque, party or product.';
    const data = this.all.data();
    if (!data) return 'Searching…';
    const n = this.total();
    return `${n.toLocaleString()} result${n === 1 ? '' : 's'}${this.term() ? ` for “${data.term}”` : ''}${this.filtered() ? ' · filtered' : ''}`;
  });

  protected readonly rowId = ({ data }: { data: Row }) => data.link;
  protected readonly kindColumns = computed<ColDef<Row>[]>(() => {
    const k = this.kind()!;
    const dated = this.dated(k);
    const cols: ColDef<Row>[] = [
      { headerName: dated ? 'Number' : 'Name', field: 'title', minWidth: 160, cellClass: 'bidi-ltr font-medium' },
      { headerName: 'Type', field: 'type', minWidth: 100, maxWidth: 150, valueFormatter: ({ value }) => (value ? words(value) : '') },
      { headerName: SEARCH_KINDS[k].party, field: 'subtitle', minWidth: 220 },
    ];
    if (dated) {
      cols.push(
        { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
        {
          headerName: 'Amount', field: 'amount', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
          valueFormatter: ({ value }) => (value === null || value === undefined ? '—' : formatMoney(value, '', false)),
        },
      );
    }
    cols.push({
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data?.status ? [{ text: words(data.status), variant: this.variant(data.status) }] : []),
    });
    return cols;
  });

  constructor() {
    effect(() => {
      this.term();
      this.filters();
      this.kind();
      untracked(() => void this.load());
    });
  }

  protected dated(kind: SearchKind): boolean {
    return kind !== 'parties' && kind !== 'products';
  }

  protected variant(status: string): StatusVariant {
    return VARIANTS[status] ?? 'neutral';
  }

  protected async load(): Promise<void> {
    if (!this.started()) return;
    const [q, f, k] = [this.term(), this.filters(), this.kind()];
    await this.all.load(this.api.search(q, ALL_TAKE, f));
    if (k) await this.one.load(this.api.search(q, KIND_TAKE, { ...f, kind: k }));
  }

  /** Changes the URL: the page reloads its results from it. */
  protected apply(patch: Partial<SearchFilters>): void {
    void this.navigator.list(this.term(), { ...this.filters(), kind: this.kind(), ...patch });
  }

  protected setDate(preset: string): void {
    if (preset === 'custom') return void this.apply({ from: this.from() || today(), to: this.to() || today() });
    const r = range(preset);
    this.apply({ from: r?.[0], to: r?.[1] });
  }

  protected setAmount(value: string): void {
    const a = AMOUNTS.find((x) => x.value === value);
    this.apply({ min: a?.min, max: a?.max });
  }

  protected clearFilters(): void {
    void this.navigator.list(this.term(), { kind: this.kind() });
  }

  protected pickQuick(s: QuickSearch): void {
    void this.navigator.list('', s.filters());
  }

  /** Enter here works like the top bar: a full number opens the record, anything else lists with the filters kept. */
  protected async submit(): Promise<void> {
    const q = this.text().trim();
    if (q.length >= SEARCH_MIN && !this.filtered()) return this.navigator.go(q, this.kind());
    await this.navigator.list(q, { ...this.filters(), kind: this.kind() });
  }

  protected open(row: Row): void {
    this.recent.add(row, row.kind);
    void this.router.navigateByUrl(row.link);
  }

  protected openRecent(r: RecentRecord): void {
    void this.router.navigateByUrl(r.link);
  }
}
