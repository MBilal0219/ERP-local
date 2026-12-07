import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { TableSkeleton } from '../../../../shared/components/table-skeleton/table-skeleton';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { VoucherRow } from '../../../accounts/data-access/accounts.models';
import { voucherLabel } from '../../../accounts/util/accounts.util';

/** Latest vouchers, newest first; a row opens the voucher. */
@Component({
  selector: 'app-recent-vouchers',
  imports: [RouterLink, HlmCardImports, HlmTableImports, EmptyState, StatusBadge, TableSkeleton, AppDatePipe, MoneyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle>Recent vouchers</h3>
        <p hlmCardDescription>Newest first</p>
      </div>
      <div hlmCardContent class="flex-1">
        @if (rows(); as list) {
          @if (list.length === 0) {
            <app-empty-state title="No vouchers yet" />
          } @else {
            <div hlmTableContainer>
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr>
                    <th hlmTh>Voucher</th>
                    <th hlmTh>Date</th>
                    <th hlmTh class="text-end">Amount</th>
                  </tr>
                </thead>
                <tbody hlmTBody>
                  @for (v of list; track v.id) {
                    <tr hlmTr>
                      <td hlmTd>
                        <a [routerLink]="['/app/accounts/vouchers', v.id]" class="flex flex-col hover:underline">
                          <span class="font-medium">{{ v.voucherNo }}</span>
                          <span class="text-muted-foreground text-xs">{{ label(v.voucherType) }}</span>
                        </a>
                      </td>
                      <td hlmTd class="text-muted-foreground whitespace-nowrap">{{ v.date | appDate }}</td>
                      <td hlmTd class="text-end whitespace-nowrap tabular-nums">
                        @if (v.status === 'Reversed') {
                          <app-status-badge variant="neutral" text="Reversed" />
                        } @else {
                          {{ v.amount | money: 'PKR' : false }}
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        } @else {
          <app-table-skeleton [headers]="['Voucher', 'Date', 'Amount']" [rows]="5" [bordered]="false" />
        }
      </div>
      <div hlmCardFooter class="justify-end">
        <a routerLink="/app/accounts/vouchers" class="text-primary text-sm underline-offset-4 hover:underline">All vouchers</a>
      </div>
    </section>
  `,
})
export class RecentVouchers {
  readonly rows = input<VoucherRow[] | null>(null);
  protected readonly label = voucherLabel;
}
