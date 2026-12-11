import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideReceiptText } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { TableSkeleton } from '../../../../shared/components/table-skeleton/table-skeleton';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { VoucherRow } from '../../../accounts/data-access/accounts.models';
import { voucherLabel } from '../../../accounts/util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

/** Latest vouchers, newest first, across the full width; the voucher number opens it. */
@Component({
  selector: 'app-recent-vouchers',
  imports: [NgScrollbar, HlmScrollAreaImports, RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmTableImports, EmptyState, StatusBadge, TableSkeleton, AppDatePipe, MoneyPipe],
  providers: [provideIcons({ lucideArrowUpRight, lucideReceiptText })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideReceiptText" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Latest vouchers</h3>
        <div hlmCardAction>
          <a hlmBtn variant="ghost" size="icon-sm" routerLink="/app/accounts/transactions/vouchers" aria-label="All vouchers">
            <ng-icon name="lucideArrowUpRight" />
          </a>
        </div>
      </div>
      <div hlmCardContent>
        @if (rows(); as list) {
          @if (list.length === 0) {
            <app-empty-state title="No vouchers yet" />
          } @else {
            <ng-scrollbar hlm orientation="horizontal">
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr class="bg-surface-2">
                    <th hlmTh>Voucher</th>
                    <th hlmTh>Type</th>
                    <th hlmTh>Date</th>
                    <th hlmTh class="hidden md:table-cell">Branch</th>
                    <th hlmTh class="hidden lg:table-cell">Narration</th>
                    <th hlmTh class="text-end">Amount</th>
                    <th hlmTh>Status</th>
                  </tr>
                </thead>
                <tbody hlmTBody>
                  @for (v of list; track v.id) {
                    <tr hlmTr>
                      <td hlmTd><a [routerLink]="['/app/accounts/transactions/vouchers', v.id]" class="font-medium hover:underline">{{ v.voucherNo }}</a></td>
                      <td hlmTd>{{ label(v.voucherType) }}</td>
                      <td hlmTd class="text-muted-foreground whitespace-nowrap">{{ v.date | appDate }}</td>
                      <td hlmTd class="hidden md:table-cell">{{ v.branchName }}</td>
                      <td hlmTd class="text-muted-foreground hidden max-w-64 truncate lg:table-cell">{{ v.narration || '—' }}</td>
                      <td hlmTd class="text-end whitespace-nowrap tabular-nums">{{ v.amount | money: 'PKR' : false }}</td>
                      <td hlmTd>
                        @if (v.status === 'Reversed') {
                          <app-status-badge variant="neutral" text="Reversed" />
                        } @else if (v.isReversal) {
                          <app-status-badge variant="warning" text="Reversal" />
                        } @else {
                          <app-status-badge variant="success" text="Posted" />
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </ng-scrollbar>
          }
        } @else {
          <app-table-skeleton [headers]="['Voucher', 'Type', 'Date', 'Amount', 'Status']" [rows]="5" [bordered]="false" />
        }
      </div>
    </section>
  `,
})
export class RecentVouchers {
  readonly rows = input<VoucherRow[] | null>(null);
  protected readonly label = voucherLabel;
}
