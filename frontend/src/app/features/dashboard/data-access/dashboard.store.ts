import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { firstValueFrom, map } from 'rxjs';
import { BranchStore } from '../../../core/company/branch.store';
import { liveRefresh } from '../../../core/live/live-refresh';
import { LiveTopics } from '../../../core/live/live.models';
import { PermissionService } from '../../../core/permissions/permission.service';
import { Permissions } from '../../../core/permissions/permissions';
import { ResourceState } from '../../../shared/util/resource-state';
import { AccountsApi } from '../../accounts/data-access/accounts.api';
import { AccountsDashboard, VoucherRow } from '../../accounts/data-access/accounts.models';
import { today } from '../../accounts/util/accounts.util';
import { PurchasingApi, PurchasingDashboard } from '../../purchasing/data-access/purchasing.api';
import { SalesApi, SalesDashboard } from '../../sales/data-access/sales.api';
import { StockApi, StockDashboard, Store } from '../../stock/data-access/stock.api';
import { DashboardPeriod, periodLabel, presetPeriod } from '../util/dashboard.util';

/**
 * One dashboard, many people: what each part shows is decided by the permissions the signed-in user's roles give
 * (the server checks the same permissions and the user's branches on every call; nothing here widens access).
 *
 * Filters: the period (here), the store (here, stock only) and the branch (the top-bar BranchStore, sent as
 * X-Branch-Id). Every part reloads when any of them changes, and when a posting touches its data.
 * Provided by the dashboard page, so the filters start fresh on each visit.
 */
@Injectable()
export class DashboardStore {
  private readonly accountsApi = inject(AccountsApi);
  private readonly stockApi = inject(StockApi);
  private readonly purchasingApi = inject(PurchasingApi);
  private readonly salesApi = inject(SalesApi);
  private readonly permissions = inject(PermissionService);
  readonly branches = inject(BranchStore);

  // What the user may see and do.
  readonly canMoney = this.permissions.can(Permissions.AccountReports.View);
  readonly canVouchers = this.permissions.can(Permissions.Vouchers.View);
  readonly canStock = this.permissions.can(Permissions.Stock.View);
  readonly canBuying = this.permissions.can(Permissions.Purchases.View);
  readonly canSales = this.permissions.can(Permissions.Sales.View);

  // Filters.
  readonly period = signal<DashboardPeriod>(presetPeriod('month', today()));
  readonly periodText = computed(() => periodLabel(this.period()));
  readonly storeId = signal<string | null>(null);
  readonly stores = signal<Store[]>([]);
  readonly store = computed(() => this.stores().find((s) => s.id === this.storeId()) ?? null);
  /** Several branches in view (no single branch picked, and the user has more than one). */
  readonly allBranches = computed(() => !this.branches.selected() && this.branches.branches().length > 1);

  // Data.
  readonly money = new ResourceState<AccountsDashboard>();
  readonly vouchers = new ResourceState<VoucherRow[]>();
  readonly stock = new ResourceState<StockDashboard>();
  readonly buying = new ResourceState<PurchasingDashboard>();
  readonly sales = new ResourceState<SalesDashboard>();

  readonly updatedAt = liveRefresh(
    [LiveTopics.vouchers, LiveTopics.accounts, LiveTopics.parties, LiveTopics.stock, LiveTopics.purchases, LiveTopics.stores, LiveTopics.sales],
    () => this.reload(true),
  );

  constructor() {
    // Branch or period changed: everything; store changed: only stock.
    effect(() => {
      this.branches.selected();
      this.period();
      untracked(() => {
        void this.loadStores();
        void this.reload(false);
      });
    });
    let first = true;
    effect(() => {
      this.storeId();
      if (first) {
        first = false;   // the first load comes with everything else
        return;
      }
      untracked(() => this.canStock() && void this.stock.load(this.stockApi.dashboard(this.period(), this.storeId())));
    });
  }

  setPeriod(p: DashboardPeriod): void {
    if (p.from && p.to && p.from <= p.to) this.period.set(p);
  }

  private reload(keep: boolean): Promise<unknown> {
    const p = this.period();
    const load = <T>(state: ResourceState<T>, source: Parameters<ResourceState<T>['load']>[0]) => (keep ? state.refresh(source) : state.load(source));
    return Promise.all([
      this.canMoney() ? load(this.money, this.accountsApi.dashboard(p)) : null,
      this.canMoney() && this.canVouchers() ? load(this.vouchers, this.accountsApi.vouchers({ page: 1, pageSize: 6 }).pipe(map((x) => x.items))) : null,
      this.canStock() ? load(this.stock, this.stockApi.dashboard(p, this.storeId())) : null,
      this.canBuying() ? load(this.buying, this.purchasingApi.dashboard(p)) : null,
      this.canSales() ? load(this.sales, this.salesApi.dashboard(p)) : null,
    ]);
  }

  private async loadStores(): Promise<void> {
    if (!this.canStock()) return;
    try {
      const list = await firstValueFrom(this.stockApi.stores());
      this.stores.set(list);
      // A store of a branch no longer in view is dropped from the filter.
      if (this.storeId() && !list.some((s) => s.id === this.storeId())) this.storeId.set(null);
    } catch {
      this.stores.set([]);
    }
  }
}
