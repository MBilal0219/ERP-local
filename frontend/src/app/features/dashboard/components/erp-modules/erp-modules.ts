import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBookOpenCheck, lucideBoxes, lucideChartLine, lucideFactory, lucideHandCoins, lucideLandmark, lucideRecycle,
  lucideShoppingCart, lucideTruck, lucideWallet,
} from '@ng-icons/lucide';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';

/** The ERP modules (docs/erp-modules) and the daily job each one takes off the owner's hands. */
const MODULES = [
  { icon: 'lucideBookOpenCheck', code: 'ACCOUNTS', title: 'Accounts & ledgers', text: 'Chart of accounts, party ledgers and a trial balance that always balances.' },
  { icon: 'lucideLandmark', code: 'CASH_BANK', title: 'Cash, bank & cheques', text: 'Receipts, payments, transfers and every cheque from issued to cleared.' },
  { icon: 'lucideBoxes', code: 'STOCK', title: 'Products & stock', text: 'Pieces, packets and kg; batches and stores with first-in first-out cost.' },
  { icon: 'lucideTruck', code: 'PURCHASING', title: 'Purchasing', text: 'Brass rod and material purchases, landed cost and vendor payments.' },
  { icon: 'lucideShoppingCart', code: 'SALES', title: 'Sales', text: 'Invoices in any unit, price lists, credit limits and customer receipts.' },
  { icon: 'lucideFactory', code: 'PRODUCTION', title: 'Production & costing', text: 'Rods into mora and nozzles, with the true cost of every batch.' },
  { icon: 'lucideRecycle', code: 'RETURNS', title: 'Returns & scrap', text: 'Customer and vendor returns, and scrap brass sold by weight.' },
  { icon: 'lucideWallet', code: 'EXPENSES', title: 'Expenses', text: 'Daily shop and factory expenses posted to the right account.' },
  { icon: 'lucideHandCoins', code: 'PAYROLL', title: 'Payroll', text: 'Daily, weekly and monthly workers, advances and wage slips.' },
  { icon: 'lucideChartLine', code: 'REPORTS', title: 'Reports', text: 'Profit, stock value, receivables and payables — live, never re-typed.' },
];

/** Dashboard card listing the ERP modules; each joins the dashboard with live tiles once it is built and switched on. */
@Component({
  selector: 'app-erp-modules',
  imports: [NgIcon, HlmCardImports, StatusBadge],
  providers: [
    provideIcons({
      lucideBookOpenCheck, lucideLandmark, lucideBoxes, lucideTruck, lucideShoppingCart, lucideFactory, lucideRecycle,
      lucideWallet, lucideHandCoins, lucideChartLine,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h3 hlmCardTitle>Your ERP</h3>
        <p hlmCardDescription>Everything a trading and manufacturing business does in a day, in one set of books.</p>
      </div>
      <div hlmCardContent>
        <ul class="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
          @for (m of modules; track m.title) {
            <li class="bg-surface-2 flex gap-3 rounded-lg border p-3">
              <span class="bg-primary/10 text-primary flex size-9 shrink-0 items-center justify-center rounded-lg">
                <ng-icon [name]="m.icon" />
              </span>
              <div class="flex min-w-0 flex-1 flex-col gap-1">
                <div class="flex flex-wrap items-center justify-between gap-2">
                  <span class="text-sm font-medium">{{ m.title }}</span>
                  @if (enabled().has(m.code)) {
                    <app-status-badge variant="success" text="On" />
                  } @else {
                    <app-status-badge variant="neutral" text="Coming soon" />
                  }
                </div>
                <span class="text-muted-foreground text-xs">{{ m.text }}</span>
              </div>
            </li>
          }
        </ul>
      </div>
    </section>
  `,
})
export class ErpModules {
  private readonly me = inject(AuthStore).me;
  protected readonly modules = MODULES;
  protected readonly enabled = computed(() => new Set(this.me()?.modules ?? []));
}
