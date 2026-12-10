import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBookOpenCheck, lucideBoxes, lucideChartLine, lucideFactory, lucideHandCoins, lucideLandmark, lucideRecycle,
  lucideShoppingCart, lucideTruck, lucideWallet, lucideLayers } from '@ng-icons/lucide';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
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

/** Compact list of the ERP modules and whether each is on; what a module does is in its tooltip. */
@Component({
  selector: 'app-erp-modules',
  imports: [NgIcon, HlmCardImports, HlmItemImports, HlmTooltipImports, StatusBadge],
  providers: [
    provideIcons({
      lucideBookOpenCheck, lucideLandmark, lucideBoxes, lucideTruck, lucideShoppingCart, lucideFactory, lucideRecycle,
      lucideWallet, lucideHandCoins, lucideChartLine, lucideLayers }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideLayers" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Modules</h3>
        <p hlmCardDescription>{{ onCount() }} of {{ modules.length }} on</p>
      </div>
      <div hlmCardContent>
        <ul class="grid gap-2 sm:grid-cols-2 xl:grid-cols-5">
          @for (m of modules; track m.code) {
            <li hlmItem variant="outline" [hlmTooltip]="m.text" [class.opacity-70]="!enabled().has(m.code)">
              <div hlmItemMedia variant="icon"><ng-icon [name]="m.icon" /></div>
              <div hlmItemContent>
                <div hlmItemTitle>{{ m.title }}</div>
              </div>
              <div hlmItemActions>
                @if (enabled().has(m.code)) {
                  <app-status-badge variant="success" text="On" />
                } @else {
                  <app-status-badge variant="neutral" text="Soon" />
                }
              </div>
            </li>
          }
        </ul>
      </div>
    </section>
  `,})
export class ErpModules {
  private readonly me = inject(AuthStore).me;
  protected readonly modules = MODULES;
  protected readonly enabled = computed(() => new Set(this.me()?.modules ?? []));
  protected readonly onCount = computed(() => MODULES.filter((m) => this.enabled().has(m.code)).length);
}
