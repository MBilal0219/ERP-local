import { ChangeDetectionStrategy, Component, computed, effect, inject, input, linkedSignal, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusVariant } from '../../../../shared/components/status-badge/status-badge';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { SearchNavigator } from '../../data-access/search-navigator';
import { SEARCH_MIN, SearchApi, SearchHit, SearchResult } from '../../data-access/search.api';

/** How many of each kind the page lists; past that it asks for a closer search. */
const PAGE_TAKE = 50;

const VARIANTS: Record<string, StatusVariant> = {
  Posted: 'success', Cleared: 'success', Open: 'info', InHand: 'info', Deposited: 'info', Issued: 'info', Draft: 'warning',
  Cancelled: 'danger', Reversed: 'danger', Bounced: 'danger',
};
const words = (s: string) => s.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/ ([A-Z])/g, (_, c: string) => ` ${c.toLowerCase()}`);

type Row = SearchHit & { group: string };

/** /app/search?q=2340 — every record whose number, name, phone, reference or SKU holds the text, by kind. */
@Component({
  selector: 'app-search-results-page',
  imports: [HlmButtonImports, HlmInputImports, HlmTabsImports, DataGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col gap-4">
      <app-page-header title="Search" [description]="description()" />
      <app-data-grid [search]="false" [selectable]="false" [rows]="rows()" [columns]="columns" [loading]="result.loading()" [error]="result.error()"
        [rowId]="rowId" [pageSize]="25" [exportTitle]="'Search: ' + (q() ?? '')"
        [emptyTitle]="term().length < min ? 'Type at least ' + min + ' letters' : 'Nothing found for “' + term() + '”'"
        emptyDescription="Try part of a bill number, a party’s name or phone, a SKU or a barcode."
        (retry)="load()" (rowClicked)="open($event)">
        <div gridFilters class="contents">
          <form class="flex w-full gap-2 sm:w-auto" (submit)="$event.preventDefault(); submit()">
            <input hlmInput type="search" class="w-full sm:w-72" placeholder="Number, name, phone, SKU…" aria-label="Search records"
              data-testid="search-page-input" [value]="text()" (input)="text.set($any($event.target).value)" />
            <button hlmBtn variant="outline" type="submit">Search</button>
          </form>
          @if (groups().length > 1) {
            <div hlmTabs [tab]="tab()" (tabActivated)="tab.set($any($event))">
              <div hlmTabsList aria-label="Kind of record" class="max-w-full overflow-x-auto">
                <button hlmTabsTrigger="">All {{ total() }}</button>
                @for (g of groups(); track g.kind) {
                  <button [hlmTabsTrigger]="g.kind">{{ g.label }} {{ g.count }}</button>
                }
              </div>
            </div>
          }
        </div>
        @if (cut(); as text) {
          <span gridSummary data-testid="search-cut">{{ text }}</span>
        }
      </app-data-grid>
    </div>
  `,
})
export class SearchResultsPage {
  private readonly api = inject(SearchApi);
  private readonly router = inject(Router);
  private readonly navigator = inject(SearchNavigator);

  /** From the URL: ?q= */
  readonly q = input<string | undefined>();
  protected readonly min = SEARCH_MIN;
  protected readonly text = linkedSignal(() => this.q() ?? '');
  protected readonly term = computed(() => (this.q() ?? '').trim());
  protected readonly tab = signal('');
  protected readonly result = new ResourceState<SearchResult>();

  protected readonly groups = computed(() => this.result.data()?.groups ?? []);
  protected readonly total = computed(() => this.groups().reduce((s, g) => s + g.count, 0));
  protected readonly rows = computed<Row[] | null>(() => {
    if (this.term().length < SEARCH_MIN) return [];
    const data = this.result.data();
    if (!data) return null;
    return data.groups.filter((g) => !this.tab() || g.kind === this.tab()).flatMap((g) => g.hits.map((h) => ({ ...h, group: g.label })));
  });
  protected readonly description = computed(() => {
    const data = this.result.data();
    if (this.term().length < SEARCH_MIN || !data) return 'Find any bill, voucher, party or product.';
    const n = this.total();
    return `${n} record${n === 1 ? '' : 's'} for “${data.term}”`;
  });
  /** Kinds with more matches than the page lists. */
  protected readonly cut = computed(() => {
    const over = this.groups().filter((g) => (!this.tab() || g.kind === this.tab()) && g.count > g.hits.length);
    return over.length ? `Showing the latest ${PAGE_TAKE} of ${over.map((g) => `${g.count} ${g.label.toLowerCase()}`).join(', ')}: type more to narrow it down.` : null;
  });

  protected readonly rowId = ({ data }: { data: Row }) => data.link;
  protected readonly columns: ColDef<Row>[] = [
    { headerName: 'Kind', field: 'group', minWidth: 120, maxWidth: 160 },
    { headerName: 'Number / name', field: 'title', minWidth: 160, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Type', field: 'type', minWidth: 100, maxWidth: 140, valueFormatter: ({ value }) => (value ? words(value) : '') },
    { headerName: 'Party / details', field: 'subtitle', minWidth: 200 },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
    {
      headerName: 'Amount', field: 'amount', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => (value === null || value === undefined ? '—' : formatMoney(value, '', false)),
    },
    {
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data?.status ? [{ text: words(data.status), variant: VARIANTS[data.status] ?? 'neutral' }] : []),
    },
  ];

  constructor() {
    effect(() => {
      this.term();
      untracked(() => {
        this.tab.set('');
        void this.load();
      });
    });
  }

  protected load(): Promise<void> {
    const q = this.term();
    if (q.length < SEARCH_MIN) return Promise.resolve();
    return this.result.load(this.api.search(q, PAGE_TAKE));
  }

  /** Enter here works like the top bar: a full number opens the record, anything else lists. */
  protected submit(): void {
    void this.navigator.go(this.text());
  }

  protected open(row: Row): void {
    void this.router.navigateByUrl(row.link);
  }
}
