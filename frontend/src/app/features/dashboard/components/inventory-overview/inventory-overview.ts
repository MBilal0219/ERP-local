import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideBoxes, lucideChartColumn, lucideCircleCheck, lucideClipboardList, lucideShapes, lucideTriangleAlert, lucideWarehouse } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatCard } from '../../../../shared/components/stat-card/stat-card';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatCompact, formatWhole } from '../../../../shared/pipes/money.pipe';
import { productTypeLabel } from '../../../products/data-access/products.api';
import { formatQty } from '../../../products/data-access/units.api';
import { STOCK_DOC_TYPE_LABELS, stockDocumentLabel, storeKindLabel } from '../../../stock/data-access/stock.api';
import { DashboardStore } from '../../data-access/dashboard.store';
import { BarList, BarRow } from '../bar-list/bar-list';
import { MonthBars, MonthSeries } from '../month-bars/month-bars';

const IN_OUT: MonthSeries[] = [
  { label: 'In', lit: 'bg-chart-1', pale: 'bg-chart-1/30' },
  { label: 'Out', lit: 'bg-chart-6', pale: 'bg-chart-6/30' },
];

/**
 * Inventory (playbook: ops) — question: "is the stock healthy, and where is it?".
 *   KPIs: stock value now · received in the period · issued in the period · low stock (warm when any)
 *   where: value by store (click = store filter) · value by product type · what is low (opens the product's stock)
 *   flow:  in vs out per month · the period's movements by kind · latest stock documents
 * Values are at cost, from the stock ledger, in the branches (and store) in view.
 */
@Component({
  selector: 'app-inventory-overview',
  imports: [
    RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmSkeletonImports, BarList, EmptyState, FormErrorAlert, MonthBars, StatCard,
  ],
  providers: [provideIcons({ lucideArrowUpRight, lucideBoxes, lucideChartColumn, lucideCircleCheck, lucideClipboardList, lucideShapes, lucideTriangleAlert, lucideWarehouse })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  template: `
    @let d = store.stock.data();
    @if (store.stock.error(); as error) {
      <app-form-error-alert [message]="error" />
    }
    <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
      <app-stat-card label="Stock value" icon="lucideBoxes" [loading]="!d" [value]="d ? compact(d.totalValue) : null" [exact]="d ? whole(d.totalValue) : null"
        [hint]="d ? storesHint() : null" link="/app/stock/on-hand" />
      <app-stat-card label="Received" icon="lucideArrowDownToLine" [loading]="!d" [value]="d ? compact(d.valueIn) : null" [exact]="d ? whole(d.valueIn) : null"
        [hint]="store.periodText()" />
      <app-stat-card label="Issued" icon="lucideArrowUpFromLine" [loading]="!d" [value]="d ? compact(d.valueOut) : null" [exact]="d ? whole(d.valueOut) : null"
        [hint]="store.periodText()" />
      <app-stat-card label="Low stock" icon="lucideTriangleAlert" [loading]="!d" [value]="d ? d.lowCount : null" [alert]="(d?.lowCount ?? 0) > 0"
        [hint]="d ? (d.outCount ? d.outCount + ' out of stock' : 'At or under reorder level') : null" link="/app/stock/on-hand" />
    </div>

    @if (d) {
      <div class="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        <section hlmCard>
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideWarehouse" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Stock by store</h3>
            <p hlmCardDescription>{{ store.storeId() ? 'Click again for all stores' : 'Click a store to look at it alone' }}</p>
          </div>
          <div hlmCardContent>
            @if (storeRows().length) {
              <app-bar-list label="Stock value by store" [rows]="storeRows()" selectable (picked)="pickStore($event)" />
            } @else {
              <app-empty-state title="No stores" description="Add a store to keep stock in it." />
            }
          </div>
        </section>

        <section hlmCard>
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideShapes" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Stock by type</h3>
            <p hlmCardDescription>Raw material, finished goods and the rest, at cost</p>
          </div>
          <div hlmCardContent>
            @if (typeRows().length) {
              <app-bar-list label="Stock value by product type" [rows]="typeRows()" />
            } @else {
              <app-empty-state title="Nothing in stock" description="Opening stock and purchases fill this in." />
            }
          </div>
        </section>

        <section hlmCard [class.border-warning]="d.lowCount > 0">
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2">
              <ng-icon name="lucideTriangleAlert" size="1.125rem" class="shrink-0" [class]="d.lowCount ? 'text-warning' : 'text-primary'" aria-hidden="true" />Running low
              <span class="bg-muted text-muted-foreground rounded-full px-2 text-xs font-medium tabular-nums">{{ d.lowCount }}</span>
            </h3>
            <p hlmCardDescription>At or under the reorder level{{ store.store() ? ' in ' + store.store()!.name : '' }}</p>
          </div>
          <div hlmCardContent>
            @if (lowRows().length) {
              <app-bar-list label="Products running low" [rows]="lowRows()" />
              @if (d.lowCount > d.low.length) {
                <a routerLink="/app/stock/on-hand" class="text-primary mt-2 inline-block px-2 text-sm underline-offset-4 hover:underline">
                  {{ d.lowCount - d.low.length }} more
                </a>
              }
            } @else {
              <div class="text-muted-foreground flex items-center gap-2 px-2 py-6 text-sm">
                <ng-icon name="lucideCircleCheck" class="text-success" />Nothing under its reorder level
              </div>
            }
          </div>
        </section>

        <section hlmCard class="md:col-span-2">
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideChartColumn" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Stock movement</h3>
            <p hlmCardDescription>Value in and out per month, at cost</p>
          </div>
          <div hlmCardContent class="grid gap-6 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
            <app-month-bars label="Stock in and out per month" [months]="flowMonths()" [series]="inOut" [format]="whole" [running]="running()" />
            <div class="flex flex-col gap-2">
              <span class="text-muted-foreground px-2 text-xs first-letter:uppercase">{{ store.periodText() }}</span>
              @if (flowRows().length) {
                <app-bar-list label="Movements in the period by kind" [rows]="flowRows()" />
              } @else {
                <p class="text-muted-foreground px-2 text-sm">No stock moved.</p>
              }
            </div>
          </div>
        </section>

        <section hlmCard>
          <div hlmCardHeader>
            <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideClipboardList" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Latest stock documents</h3>
            <div hlmCardAction>
              <a hlmBtn variant="ghost" size="icon-sm" routerLink="/app/stock/documents" aria-label="All stock documents"><ng-icon name="lucideArrowUpRight" /></a>
            </div>
          </div>
          <div hlmCardContent>
            @if (recentRows().length) {
              <app-bar-list label="Latest stock documents" [rows]="recentRows()" />
            } @else {
              <p class="text-muted-foreground px-2 text-sm">No opening stock, transfers or counts yet.</p>
            }
          </div>
        </section>
      </div>
    } @else if (!store.stock.error()) {
      <div class="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-busy="true" aria-label="Loading stock">
        <hlm-skeleton class="h-64 rounded-xl" /><hlm-skeleton class="h-64 rounded-xl" /><hlm-skeleton class="h-64 rounded-xl" />
      </div>
    }
  `,
})
export class InventoryOverview {
  protected readonly store = inject(DashboardStore);
  protected readonly inOut = IN_OUT;
  protected readonly whole = (v: number) => formatWhole(v);
  protected readonly compact = (v: number) => `PKR ${formatCompact(v)}`;

  protected readonly running = computed(() => this.store.period().preset !== 'last');
  protected readonly storesHint = computed(() => {
    const d = this.store.stock.data();
    if (!d) return null;
    const picked = this.store.store();
    return picked ? picked.name : `${d.stores.length} ${d.stores.length === 1 ? 'store' : 'stores'} · as of ${formatAppDate(d.to)}`;
  });

  protected readonly storeRows = computed<BarRow[]>(() => {
    const d = this.store.stock.data();
    if (!d) return [];
    const many = new Set(d.stores.map((s) => s.branchId)).size > 1;
    return [...d.stores].sort((a, b) => b.value - a.value).map((s) => ({
      key: s.storeId, label: s.name, sub: many ? s.branchName : storeKindLabel(s.kind), value: s.value, display: formatWhole(s.value),
      tip: `${s.products} ${s.products === 1 ? 'product' : 'products'} in stock`, active: this.store.storeId() === s.storeId,
    }));
  });

  protected readonly typeRows = computed<BarRow[]>(() => {
    const d = this.store.stock.data();
    if (!d) return [];
    const total = d.types.reduce((s, t) => s + Math.max(0, t.value), 0);
    return d.types.map((t) => ({
      key: t.type, label: productTypeLabel(t.type), value: t.value,
      display: `${formatWhole(t.value)}${total > 0 ? ' · ' + share(t.value, total) : ''}`,
    }));
  });

  protected readonly lowRows = computed<BarRow[]>(() =>
    (this.store.stock.data()?.low ?? []).map((l) => ({
      key: l.productId, label: l.name, sub: l.sku, warn: true,
      // The bar shows how much of the reorder level is left.
      value: l.reorderLevel > 0 ? Math.max(0, l.qty) / l.reorderLevel : 0,
      display: l.qty <= 0 ? 'Out of stock' : `${formatQty(l.qty)} / ${formatQty(l.reorderLevel)} ${l.unit}`,
      tip: `Reorder level ${formatQty(l.reorderLevel)} ${l.unit}`, link: ['/app/stock/on-hand', l.productId],
    })));

  protected readonly flowMonths = computed(() => (this.store.stock.data()?.months ?? []).map((m) => ({ month: m.month, values: [m.in, m.out] })));

  protected readonly flowRows = computed<BarRow[]>(() =>
    (this.store.stock.data()?.flows ?? []).map((f) => ({
      key: f.docType, label: STOCK_DOC_TYPE_LABELS[f.docType] ?? f.docType, sub: `${f.documents} ${f.documents === 1 ? 'doc' : 'docs'}`,
      value: f.valueIn + f.valueOut, display: f.valueIn >= f.valueOut ? `+${formatCompact(f.valueIn)}` : `−${formatCompact(f.valueOut)}`,
      tip: `In ${formatWhole(f.valueIn)} · Out ${formatWhole(f.valueOut)}`,
    })));

  protected readonly recentRows = computed<BarRow[]>(() =>
    (this.store.stock.data()?.recent ?? []).map((r) => ({
      key: r.id, label: r.docNo, sub: `${stockDocumentLabel(r.kind)} · ${formatAppDate(r.date)}`, value: Math.abs(r.value), display: formatWhole(r.value),
      tip: r.toStoreName ? `${r.storeName} → ${r.toStoreName}` : r.storeName, link: ['/app/stock/documents', r.id],
    })));

  protected pickStore(id: string): void {
    this.store.storeId.set(this.store.storeId() === id ? null : id);
  }
}

function share(value: number, total: number): string {
  const pct = (value / total) * 100;
  return pct > 0 && pct < 0.1 ? '<0.1%' : `${Math.trunc(pct * 10) / 10}%`;
}
