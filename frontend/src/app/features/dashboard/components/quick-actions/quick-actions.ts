import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowDownLeft, lucideArrowLeftRight, lucideArrowUpRight, lucideChevronDown, lucideClipboardCheck, lucideFilePlus2, lucidePackagePlus,
  lucideShoppingCart, lucideUserPlus,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { DashboardFocus } from '../../util/dashboard-plan';

interface Action {
  label: string;
  icon: string;
  link: string;
  /** Which work it belongs to: the user's focus puts its own actions first. */
  area: DashboardFocus;
}

/**
 * The everyday "new …" actions the user may actually do (each needs its own permission; the target page checks it too).
 * The user's focus decides the order; the first three are buttons, the rest sit under "More".
 */
@Component({
  selector: 'app-quick-actions',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmDropdownMenuImports],
  providers: [provideIcons({
    lucideArrowDownLeft, lucideArrowLeftRight, lucideArrowUpRight, lucideChevronDown, lucideClipboardCheck, lucideFilePlus2, lucidePackagePlus,
    lucideShoppingCart, lucideUserPlus,
  })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'contents' },
  template: `
    @for (a of primary(); track a.link; let first = $first) {
      <a hlmBtn size="sm" [variant]="first ? 'default' : 'outline'" [routerLink]="a.link"><ng-icon [name]="a.icon" />{{ a.label }}</a>
    }
    @if (more().length) {
      <button hlmBtn size="sm" variant="outline" type="button" [hlmDropdownMenuTrigger]="menu" align="end">More<ng-icon name="lucideChevronDown" /></button>
      <ng-template #menu>
        <hlm-dropdown-menu class="w-52">
          @for (a of more(); track a.link) {
            <a hlmDropdownMenuItem [routerLink]="a.link"><ng-icon [name]="a.icon" />{{ a.label }}</a>
          }
        </hlm-dropdown-menu>
      </ng-template>
    }
  `,
})
export class QuickActions {
  private readonly permissions = inject(PermissionService);
  readonly focus = input.required<DashboardFocus>();

  private readonly buy = this.permissions.can(Permissions.Purchases.Manage);
  private readonly stock = this.permissions.can(Permissions.Stock.Post);
  private readonly vouchers = this.permissions.can(Permissions.Vouchers.Create);
  private readonly parties = this.permissions.can(Permissions.Parties.Manage);

  private readonly actions = computed<Action[]>(() => {
    const list: Action[] = [];
    if (this.buy()) list.push({ label: 'New purchase', icon: 'lucideShoppingCart', link: '/app/purchasing/purchases/new', area: 'purchasing' });
    if (this.stock()) {
      list.push({ label: 'Stock transfer', icon: 'lucideArrowLeftRight', link: '/app/stock/documents/new/transfer', area: 'inventory' });
      list.push({ label: 'Stock count', icon: 'lucideClipboardCheck', link: '/app/stock/documents/new/count', area: 'inventory' });
      list.push({ label: 'Opening stock', icon: 'lucidePackagePlus', link: '/app/stock/documents/new/opening', area: 'inventory' });
    }
    if (this.vouchers()) {
      list.push({ label: 'Cash receipt', icon: 'lucideArrowDownLeft', link: '/app/accounts/transactions/vouchers/new/cash-receipt', area: 'finance' });
      list.push({ label: 'Cash payment', icon: 'lucideArrowUpRight', link: '/app/accounts/transactions/vouchers/new/cash-payment', area: 'finance' });
      list.push({ label: 'New voucher', icon: 'lucideFilePlus2', link: '/app/accounts/transactions/vouchers', area: 'finance' });
    }
    if (this.parties()) list.push({ label: 'New party', icon: 'lucideUserPlus', link: '/app/accounts/chart/parties/new', area: 'finance' });
    const focus = this.focus();
    // Stable sort: the user's own area first, the rest in the order above.
    return list.map((a, i) => ({ a, i })).sort((x, y) => Number(y.a.area === focus) - Number(x.a.area === focus) || x.i - y.i).map((x) => x.a);
  });

  protected readonly primary = computed(() => this.actions().slice(0, 3));
  protected readonly more = computed(() => this.actions().slice(3));
}
