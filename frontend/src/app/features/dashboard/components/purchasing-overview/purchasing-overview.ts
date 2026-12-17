import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideCalendarClock, lucideChartColumn, lucideCircleCheck, lucideTruck } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatCard, StatDelta } from '../../../../shared/components/stat-card/stat-card';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatCompact, formatWhole } from '../../../../shared/pipes/money.pipe';
import { DashboardStore } from '../../data-access/dashboard.store';
import { dayRange, deltaOf } from '../../util/dashboard.util';
import { BarList, BarRow } from '../bar-list/bar-list';
import { MonthBars, MonthSeries } from '../month-bars/month-bars';

const BOUGHT: MonthSeries[] = [{ label: 'Purchases', lit: 'bg-chart-1', pale: 'bg-chart-1/30' }];

/**
 * Purchasing (playbook: finance, payables side) — question: "what are we buying, and whom do we owe?".
 *   KPIs: purchases in the period vs the period before (spend: grey delta) · payables · overdue (warm) · drafts to post
 *   then: purchases per month · biggest vendors in the period · vendors with overdue bills (open their ledger)
 * Purchases follow the top-bar branch; payables are those of the Payables page (every branch the user may see).
 */
@Component({
  selector: 'app-purchasing-overview',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmSkeletonImports, BarList, FormErrorAlert, MonthBars, StatCard],
  providers: [provideIcons({ lucideArrowUpRight, lucideCalendarClock, lucideChartColumn, lucideCircleCheck, lucideTruck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  template: `
    @let d = store.buying.data();
    @if (store.buying.error(); as error) {
      <app-form-error-alert [message]="error" />
    }
    <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <app-stat-card label="Purchases" icon="lucideShoppingCart" [loading]="!d" [value]="d ? compact(d.total) : null" [exact]="d ? whole(d.total) : null"
        [delta]="delta()" [hint]="d ? store.periodText() + ' · ' + d.count + (d.count === 1 ? ' bill' : ' bills') : null" link="/app/purchasing/purchases" />
      <app-stat-card label="Owed to vendors" icon="lucideHandCoins" [loading]="!d" [value]="d ? compact(d.payable) : null" [exact]="d ? whole(d.payable) : null"
        [hint]="d && d.advances ? 'Advances ' + whole(d.advances) : 'Payables'" link="/app/purchasing/payables" />
      <app-stat-card label="Overdue" icon="lucideCalendarClock" [loading]="!d" [value]="d ? compact(d.overdue) : null" [exact]="d ? whole(d.overdue) : null"
        [alert]="(d?.overdue ?? 0) > 0" [hint]="d ? overdueHint() : null" link="/app/purchasing/payables" />
      <app-stat-card label="Drafts to post" icon="lucideFileClock" [loading]="!d" [value]="d ? d.drafts : null" [alert]="(d?.drafts ?? 0) > 0"
        [hint]="d && d.drafts ? whole(d.draftsValue) + ' not in stock yet' : 'None waiting'" link="/app/purchasing/purchases" />
    </div>

    @if (d) {
      <div class="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        <section hlmCard>
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideChartColumn" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Purchases per month</h3>
            <p hlmCardDescription>Posted bills, freight and charges included</p>
          </div>
          <div hlmCardContent>
            <app-month-bars label="Purchases per month" [months]="months()" [series]="bought" [format]="whole" [running]="store.period().preset !== 'last'" />
          </div>
        </section>

        <section hlmCard>
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideTruck" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Biggest vendors</h3>
            <p hlmCardDescription class="first-letter:uppercase">{{ store.periodText() }}</p>
          </div>
          <div hlmCardContent>
            @if (vendorRows().length) {
              <app-bar-list label="Biggest vendors in the period" [rows]="vendorRows()" />
            } @else {
              <p class="text-muted-foreground px-2 py-6 text-sm">No purchases posted in this period.</p>
            }
          </div>
        </section>

        <section hlmCard [class.border-warning]="d.overdue > 0">
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2">
              <ng-icon name="lucideCalendarClock" size="1.125rem" class="shrink-0" [class]="d.overdue ? 'text-warning' : 'text-primary'" aria-hidden="true" />Overdue to vendors
            </h3>
            <div hlmCardAction>
              <a hlmBtn variant="ghost" size="icon-sm" routerLink="/app/purchasing/payables" aria-label="Payables"><ng-icon name="lucideArrowUpRight" /></a>
            </div>
          </div>
          <div hlmCardContent>
            @if (overdueRows().length) {
              <app-bar-list label="Vendors with overdue bills" [rows]="overdueRows()" />
            } @else {
              <div class="text-muted-foreground flex items-center gap-2 px-2 py-6 text-sm">
                <ng-icon name="lucideCircleCheck" class="text-success" />No bill is past its due date
              </div>
            }
          </div>
        </section>
      </div>
    } @else if (!store.buying.error()) {
      <div class="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-busy="true" aria-label="Loading purchases">
        <hlm-skeleton class="h-60 rounded-xl" /><hlm-skeleton class="h-60 rounded-xl" /><hlm-skeleton class="h-60 rounded-xl" />
      </div>
    }
  `,
})
export class PurchasingOverview {
  protected readonly store = inject(DashboardStore);
  protected readonly bought = BOUGHT;
  protected readonly whole = (v: number) => formatWhole(v);
  protected readonly compact = (v: number) => `PKR ${formatCompact(v)}`;

  /** Spend is neither good nor bad: the change is shown in grey. */
  protected readonly delta = computed<StatDelta | null>(() => {
    const d = this.store.buying.data();
    if (!d) return null;
    const change = deltaOf(d.total, d.previousTotal, `${dayRange(d.previousFrom, d.previousTo)}: ${formatWhole(d.previousTotal)}`);
    return change ? { ...change, tone: 'neutral' } : null;
  });

  protected readonly overdueHint = computed(() => {
    const n = this.store.buying.data()?.overdueVendors.length ?? 0;
    return n ? `${n} ${n === 1 ? 'vendor' : 'vendors'} past due` : 'Nothing past due';
  });

  protected readonly months = computed(() => (this.store.buying.data()?.months ?? []).map((m) => ({ month: m.month, values: [m.total] })));

  protected readonly vendorRows = computed<BarRow[]>(() =>
    (this.store.buying.data()?.topVendors ?? []).map((v) => ({
      key: v.partyId, label: v.name, sub: `${v.count} ${v.count === 1 ? 'bill' : 'bills'}`, value: v.total, display: formatWhole(v.total),
      link: ['/app/accounts/chart/parties', v.partyId],
    })));

  protected readonly overdueRows = computed<BarRow[]>(() =>
    (this.store.buying.data()?.overdueVendors ?? []).map((v) => ({
      key: v.partyId, label: v.name, sub: v.oldestDue ? `due since ${formatAppDate(v.oldestDue)}` : null, value: v.overdue,
      display: formatWhole(v.overdue), warn: true, link: ['/app/accounts/transactions/ledger', v.accountId],
    })));
}
