import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { PayablesReport, PayablesRow, PurchasingApi } from '../../data-access/purchasing.api';

const money = ({ value }: { value: number | null | undefined }) => (value ? formatMoney(value, '', false) : '—');
const amountCol = (headerName: string, field: keyof PayablesRow, danger = false): ColDef<PayablesRow> => ({
  headerName, field, type: 'rightAligned', minWidth: 110, maxWidth: 160, valueFormatter: money,
  cellClass: `text-end bidi-ltr tabular-nums${danger ? ' text-destructive' : ''}`,
});

/** /app/purchasing/payables — what is owed to each vendor, aged by when each bill fell due (oldest bill paid first). */
@Component({
  selector: 'app-payables-page',
  imports: [HlmFieldImports, HlmInputImports, AppDatePicker, DataGrid, LivePulse, PageHeader, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Payables" description="What you owe each vendor, by how long it has been due. Payments clear the oldest bill first.">
      <app-live-pulse [at]="updatedAt()" />
    </app-page-header>
    <div class="grid gap-4 sm:grid-cols-3">
      <app-stat-card label="Owed to vendors" icon="lucideBanknote" [value]="money(report.data()?.total ?? null)" [loading]="report.loading() && !report.data()" />
      <app-stat-card label="Overdue" icon="lucideCalendarClock" [value]="money(overdue())" [loading]="report.loading() && !report.data()" />
      <app-stat-card label="Advances paid" icon="lucideTrendingDown" [value]="money(report.data()?.advances ?? null)" [loading]="report.loading() && !report.data()" />
    </div>
    <app-data-grid [search]="false" [rows]="rows()" [columns]="columns" [loading]="report.loading()" [error]="report.error()" [rowId]="rowId"
      emptyTitle="Nothing owed" emptyDescription="Vendors you owe money to show here, aged by when each bill fell due."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search vendor…" aria-label="Search vendors"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <div hlmField class="w-44">
          <label hlmFieldLabel for="payables-asof">As of</label>
          <app-date-picker inputId="payables-asof" [value]="asOf()" (valueChange)="asOf.set($event || today())" />
        </div>
      </div>
    </app-data-grid>
  `,
})
export class PayablesPage {
  private readonly api = inject(PurchasingApi);
  private readonly router = inject(Router);

  protected readonly today = today;
  protected readonly asOf = signal(today());
  protected readonly search = signal('');
  protected readonly report = new ResourceState<PayablesReport>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.report.data()?.rows.filter((r) => !term || `${r.code} ${r.name}`.toLowerCase().includes(term)) ?? null;
  });
  protected readonly overdue = computed(() =>
    this.report.data()?.rows.reduce((s, r) => s + r.days1To30 + r.days31To60 + r.days61To90 + r.over90, 0) ?? null);

  protected readonly rowId = ({ data }: { data: PayablesRow }) => data.partyId;
  protected readonly money = (v: number | null) => (v === null ? null : formatMoney(v));
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases, LiveTopics.vouchers, LiveTopics.parties], () => this.report.refresh(this.query()));
  protected readonly columns: ColDef<PayablesRow>[] = [
    { headerName: 'Vendor', field: 'name', minWidth: 200, cellClass: 'font-medium' },
    { headerName: 'Code', field: 'code', minWidth: 90, maxWidth: 120, cellClass: 'bidi-ltr' },
    { headerName: 'Credit', field: 'creditDays', minWidth: 80, maxWidth: 100, type: 'rightAligned', cellClass: 'text-end tabular-nums', valueFormatter: ({ value }) => (value ? `${value} d` : '—') },
    {
      headerName: 'Balance', field: 'balance', type: 'rightAligned', minWidth: 130, maxWidth: 170, cellClass: 'text-end bidi-ltr tabular-nums font-medium',
      valueFormatter: ({ value }) => (value < 0 ? `${formatMoney(-value, '', false)} adv` : formatMoney(value ?? 0, '', false)),
    },
    amountCol('Not due', 'notDue'),
    amountCol('1–30', 'days1To30', true),
    amountCol('31–60', 'days31To60', true),
    amountCol('61–90', 'days61To90', true),
    amountCol('90+', 'over90', true),
    { headerName: 'Oldest due', field: 'oldestDue', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
  ];

  constructor() {
    effect(() => {
      this.asOf();
      untracked(() => this.reload());
    });
  }

  protected reload(): void {
    void this.report.load(this.query());
  }

  protected open(row: PayablesRow): void {
    void this.router.navigate(['/app/accounts/transactions/ledger', row.accountId]);
  }

  private query() {
    return this.api.payables(this.asOf(), null);
  }
}
