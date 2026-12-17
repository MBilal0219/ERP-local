import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideGitCompareArrows } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { formatWhole } from '../../../../shared/pipes/money.pipe';
import { DashboardStore } from '../../data-access/dashboard.store';
import { BarList, BarRow } from '../bar-list/bar-list';

type Metric = 'income' | 'expense' | 'profit' | 'stock' | 'purchases';

interface BranchFigures {
  id: string;
  name: string;
  income: number | null;
  expense: number | null;
  profit: number | null;
  stock: number | null;
  purchases: number | null;
}

const METRICS: { value: Metric; label: string; lead: string }[] = [
  { value: 'income', label: 'Income', lead: 'Most income' },
  { value: 'profit', label: 'Profit', lead: 'Most profit' },
  { value: 'expense', label: 'Costs', lead: 'Highest costs' },
  { value: 'stock', label: 'Stock', lead: 'Most stock' },
  { value: 'purchases', label: 'Purchases', lead: 'Most bought' },
];

/**
 * Branches side by side (only with several branches in view, i.e. "All branches" in the top bar).
 * Each figure comes from its own module and appears only with that module's permission:
 * income / costs / profit (accounts, the period), stock value (stock, now), purchases (purchasing, the period).
 * Leaders are named only when at least two branches have a figure; a click on a branch narrows the whole dashboard to it.
 */
@Component({
  selector: 'app-branch-comparison',
  imports: [NgIcon, NgScrollbar, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmTableImports, BarList],
  providers: [provideIcons({ lucideGitCompareArrows })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2">
          <ng-icon name="lucideGitCompareArrows" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Branches compared
        </h3>
        <p hlmCardDescription>Click a branch to see the dashboard for it alone</p>
        <div hlmCardAction class="flex flex-wrap gap-1" role="group" aria-label="Compare by">
          @for (m of metrics(); track m.value) {
            <button hlmBtn size="sm" type="button" [variant]="metric() === m.value ? 'default' : 'ghost'" [attr.aria-pressed]="metric() === m.value"
              (click)="chosen.set(m.value)">{{ m.label }}</button>
          }
        </div>
      </div>
      <div hlmCardContent class="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        <div class="flex flex-col gap-3">
          @if (leaders().length) {
            <div class="flex flex-wrap gap-2" aria-label="Leaders">
              @for (l of leaders(); track l.label) {
                <span hlmBadge [variant]="l.warn ? 'destructive' : 'secondary'">{{ l.label }}: {{ l.name }}</span>
              }
            </div>
          }
          <app-bar-list [label]="'Branches by ' + current().label.toLowerCase()" [rows]="bars()" selectable (picked)="open($event)" />
        </div>
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh>Branch</th>
                @for (m of metrics(); track m.value) {
                  <th hlmTh class="text-end">{{ m.label }}</th>
                }
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (b of rows(); track b.id) {
                <tr hlmTr class="cursor-pointer" tabindex="0" (click)="open(b.id)" (keydown.enter)="open(b.id)">
                  <td hlmTd class="font-medium">{{ b.name }}</td>
                  @for (m of metrics(); track m.value) {
                    <td hlmTd class="text-end tabular-nums" [class.text-destructive]="m.value === 'profit' && (b.profit ?? 0) < 0">{{ fmt(b[m.value]) }}</td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </ng-scrollbar>
      </div>
    </section>
  `,
})
export class BranchComparison {
  private readonly store = inject(DashboardStore);
  protected readonly chosen = signal<Metric | null>(null);

  protected readonly metrics = computed(() => {
    const money = !!this.store.money.data();
    const stock = !!this.store.stock.data() && !this.store.storeId();
    const buying = !!this.store.buying.data();
    return METRICS.filter((m) => (m.value === 'stock' ? stock : m.value === 'purchases' ? buying : money));
  });
  protected readonly metric = computed(() => {
    const list = this.metrics();
    const c = this.chosen();
    return c && list.some((m) => m.value === c) ? c : (list[0]?.value ?? 'income');
  });
  protected readonly current = computed(() => METRICS.find((m) => m.value === this.metric())!);

  protected readonly rows = computed<BranchFigures[]>(() => {
    const money = this.store.money.data();
    const stock = this.store.storeId() ? null : this.store.stock.data();
    const buying = this.store.buying.data();
    return this.store.branches.branches().map((b) => {
      const m = money?.branches.find((x) => x.id === b.id);
      return {
        id: b.id, name: b.name,
        income: money ? (m?.income ?? 0) : null,
        expense: money ? (m?.expense ?? 0) : null,
        profit: money ? (m?.income ?? 0) - (m?.expense ?? 0) : null,
        stock: stock ? stock.stores.filter((s) => s.branchId === b.id).reduce((s, x) => s + x.value, 0) : null,
        purchases: buying ? (buying.branches.find((x) => x.branchId === b.id)?.total ?? 0) : null,
      };
    });
  });

  protected readonly bars = computed<BarRow[]>(() => {
    const key = this.metric();
    return [...this.rows()].sort((a, b) => (b[key] ?? 0) - (a[key] ?? 0)).map((b) => ({
      key: b.id, label: b.name, value: b[key] ?? 0, display: this.fmt(b[key]), warn: key === 'profit' && (b.profit ?? 0) < 0,
    }));
  });

  /** Named only when two or more branches have a figure, so a lone number never "leads". */
  protected readonly leaders = computed(() => {
    const out: { label: string; name: string; warn?: boolean }[] = [];
    for (const m of this.metrics()) {
      if (m.value === 'expense') continue;
      const withData = this.rows().filter((b) => (b[m.value] ?? 0) > 0);
      if (withData.length < 2) continue;
      const top = withData.reduce((a, b) => ((b[m.value] ?? 0) > (a[m.value] ?? 0) ? b : a));
      out.push({ label: m.lead, name: top.name });
    }
    const losing = this.rows().filter((b) => (b.profit ?? 0) < 0);
    if (losing.length) out.push({ label: losing.length === 1 ? 'Loss' : 'Losses', name: losing.map((b) => b.name).join(', '), warn: true });
    return out;
  });

  protected fmt(v: number | null): string {
    return v === null ? '—' : formatWhole(v);
  }

  protected open(branchId: string): void {
    this.store.branches.select(branchId);
  }
}
