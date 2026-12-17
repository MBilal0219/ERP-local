import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideCalendarClock, lucideChartColumn, lucideCircleCheck, lucideTruck } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatWhole } from '../../../../shared/pipes/money.pipe';
import { DashboardStore } from '../../data-access/dashboard.store';
import { BarList, BarRow } from '../bar-list/bar-list';
import { MonthBars, MonthSeries } from '../month-bars/month-bars';

const BOUGHT: MonthSeries[] = [{ label: 'Purchases', lit: 'bg-chart-1', pale: 'bg-chart-1/30' }];

/**
 * Purchasing (playbook: finance, payables side) — question: "what are we buying, and whom do we owe?".
 *   (its headline numbers — purchases, owed to vendors, overdue, drafts — are in the dashboard's key numbers row)
 *   then: purchases per month · biggest vendors in the period · vendors with overdue bills (open their ledger)
 * Purchases follow the top-bar branch; payables are those of the Payables page (every branch the user may see).
 */
@Component({
  selector: 'app-purchasing-overview',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmSkeletonImports, BarList, FormErrorAlert, MonthBars],
  providers: [provideIcons({ lucideArrowUpRight, lucideCalendarClock, lucideChartColumn, lucideCircleCheck, lucideTruck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  template: `
    @let d = store.buying.data();
    @if (store.buying.error(); as error) {
      <app-form-error-alert [message]="error" />
    }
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
