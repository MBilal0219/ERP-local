import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { StatCard, StatDelta } from '../../../../shared/components/stat-card/stat-card';
import { formatCompact, formatWhole } from '../../../../shared/pipes/money.pipe';
import { DashboardStore } from '../../data-access/dashboard.store';
import { DashboardFocus } from '../../util/dashboard-plan';
import { dayRange, deltaOf } from '../../util/dashboard.util';

type Area = 'money' | 'stock' | 'buying';

interface KeyNumber {
  key: string;
  label: string;
  icon: string;
  value: string | number | null;
  exact: string | null;
  hint: string | null;
  link: string | null;
  delta: StatDelta | null;
  alert: boolean;
  loading: boolean;
}

/**
 * The headline numbers of the whole dashboard, in one row above every section (dashboard-design: header → KPI cards →
 * main view). Each permission the user has adds its numbers; sales lead, then the user's main work:
 *   sales:      sales in the period net of returns (vs the period before), invoices · returns · drafts
 *   money:      income · profit (vs the period before) · cash & bank · owed to you
 *   inventory:  stock value (in / out in the period) · low stock (warm when any)
 *   purchasing: purchases (grey delta: spend is neither good nor bad, drafts to post) · owed to vendors (warm when overdue)
 * The sections below show the breakdowns behind these numbers, so they are not repeated as cards there.
 */
@Component({
  selector: 'app-key-numbers',
  imports: [StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'grid grid-cols-[repeat(2,minmax(0,1fr))] gap-3 sm:gap-4', '[class]': 'cols()', role: 'list', 'aria-label': 'Key numbers' },
  template: `
    @for (n of numbers(); track n.key) {
      <app-stat-card role="listitem" [attr.data-testid]="'kpi-' + n.key" [label]="n.label" [icon]="n.icon" [loading]="n.loading"
        [value]="n.value" [exact]="n.exact" [hint]="n.hint" [link]="n.link" [delta]="n.delta" [alert]="n.alert" />
    }
  `,
})
export class KeyNumbers {
  protected readonly store = inject(DashboardStore);
  readonly focus = input.required<DashboardFocus>();

  private readonly order = computed<Area[]>(() =>
    this.focus() === 'inventory' ? ['stock', 'buying', 'money'] : this.focus() === 'purchasing' ? ['buying', 'stock', 'money'] : ['money', 'stock', 'buying']);

  protected readonly numbers = computed<KeyNumber[]>(() => [...(this.store.canSales() ? this.sales() : []),
    ...this.order().flatMap((area) => {
      if (area === 'money') return this.store.canMoney() ? this.money() : [];
      if (area === 'stock') return this.store.canStock() ? this.stock() : [];
      return this.store.canBuying() ? this.buying() : [];
    })]);
  /** Columns on a wide screen that leave no half-empty row: 9 cards → 3 × 3, 5 → one row of 5. */
  protected readonly cols = computed(() => {
    const n = this.numbers().length;
    return n % 4 === 0 || n < 5 ? 'xl:grid-cols-4' : n % 3 === 0 ? 'xl:grid-cols-3' : n === 5 ? 'xl:grid-cols-5' : 'xl:grid-cols-4';
  });

  private sales(): KeyNumber[] {
    const s = this.store.sales;
    const d = s.data();
    const loading = !d && !s.error();
    const parts = d ? [d.count ? plural(d.count, 'invoice', 'invoices') : 'No invoices',
      d.returns ? `Returns ${formatCompact(d.returns)}` : null, d.drafts ? `${plural(d.drafts, 'draft', 'drafts')} to post` : null] : [];
    return [
      num('sales', 'Sales', 'lucideBanknote', loading, d ? d.total : null, {
        hint: d ? parts.filter(Boolean).join(' · ') : null, link: '/app/sales/invoices',
        delta: d ? deltaOf(d.total, d.previousTotal, `${dayRange(d.previousFrom, d.previousTo)}: ${formatWhole(d.previousTotal)}`) : null,
      }),
    ];
  }

  private money(): KeyNumber[] {
    const s = this.store.money;
    const d = s.data();
    const loading = !d && !s.error();
    const period = this.store.periodText();
    const was = d ? `${dayRange(d.previousFrom, d.previousTo)}: ` : '';
    const income = d?.summary.monthIncome ?? 0;
    const profit = d?.summary.monthProfit ?? 0;
    const prevProfit = d ? d.previousIncome - d.previousExpense : 0;
    const cash = d ? d.summary.cash + d.summary.bank : 0;
    return [
      num('income', 'Income', 'lucideTrendingUp', loading, d ? income : null, {
        hint: period, link: '/app/accounts/reports/profit-and-loss',
        delta: d ? deltaOf(income, d.previousIncome, was + formatWhole(d.previousIncome)) : null,
      }),
      num('profit', 'Profit', 'lucidePiggyBank', loading, d ? profit : null, {
        hint: period, link: '/app/accounts/reports/profit-and-loss', alert: !!d && profit < 0,
        delta: d ? deltaOf(profit, prevProfit, was + formatWhole(prevProfit)) : null,
      }),
      num('cash', 'Cash & bank', 'lucideLandmark', loading, d ? cash : null, {
        hint: d ? (d.summary.chequesInHand ? `Cheques in hand ${formatWhole(d.summary.chequesInHand)}` : `Cash ${formatWhole(d.summary.cash)} · Bank ${formatWhole(d.summary.bank)}`) : null,
        link: '/app/accounts/cash-bank',
      }),
      num('receivable', 'Owed to you', 'lucideHandCoins', loading, d ? d.summary.receivable : null, {
        hint: d ? (d.receivableParties ? plural(d.receivableParties, 'party', 'parties') : 'Nobody owes you') : null, link: '/app/accounts/chart/parties',
      }),
    ];
  }

  private stock(): KeyNumber[] {
    const s = this.store.stock;
    const d = s.data();
    const loading = !d && !s.error();
    const picked = this.store.store();
    return [
      num('stock-value', 'Stock value', 'lucideBoxes', loading, d ? d.totalValue : null, {
        hint: d ? `${picked ? picked.name + ' · ' : ''}In ${formatCompact(d.valueIn)} · Out ${formatCompact(d.valueOut)}` : null,
        link: '/app/stock/on-hand',
      }),
      {
        key: 'low-stock', label: 'Low stock', icon: 'lucideTriangleAlert', loading, value: d ? d.lowCount : null, exact: null,
        hint: d ? (d.outCount ? `${d.outCount} out of stock` : 'At or under reorder level') : null,
        link: '/app/stock/on-hand', delta: null, alert: (d?.lowCount ?? 0) > 0,
      },
    ];
  }

  private buying(): KeyNumber[] {
    const s = this.store.buying;
    const d = s.data();
    const loading = !d && !s.error();
    const change = d ? deltaOf(d.total, d.previousTotal, `${dayRange(d.previousFrom, d.previousTo)}: ${formatWhole(d.previousTotal)}`) : null;
    const vendors = d?.overdueVendors.length ?? 0;
    return [
      num('purchases', 'Purchases', 'lucideShoppingCart', loading, d ? d.total : null, {
        hint: d ? (d.count ? plural(d.count, 'bill', 'bills') : 'No bills') + (d.drafts ? ` · ${plural(d.drafts, 'draft', 'drafts')} to post` : '') : null,
        link: '/app/purchasing/purchases', delta: change ? { ...change, tone: 'neutral' } : null,
      }),
      num('payable', 'Owed to vendors', 'lucideReceipt', loading, d ? d.payable : null, {
        hint: d ? (d.overdue ? `${formatCompact(d.overdue)} overdue · ${plural(vendors, 'vendor', 'vendors')}` : 'Nothing past due') : null,
        link: '/app/purchasing/payables', alert: (d?.overdue ?? 0) > 0,
      }),
    ];
  }
}

/** A money card: compact on the card, exact in the tooltip. */
function num(
  key: string, label: string, icon: string, loading: boolean, amount: number | null,
  more: { hint: string | null; link: string | null; delta?: StatDelta | null; alert?: boolean },
): KeyNumber {
  return {
    key, label, icon, loading,
    value: amount === null ? null : `PKR ${formatCompact(amount)}`,
    exact: amount === null ? null : formatWhole(amount),
    hint: more.hint, link: more.link, delta: more.delta ?? null, alert: more.alert ?? false,
  };
}

function plural(n: number, one: string, many: string): string {
  return `${n} ${n === 1 ? one : many}`;
}
