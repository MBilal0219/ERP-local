import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { StatementRow } from '../../data-access/accounts.models';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

/** One section of a financial statement as an indented tree; accounts link to their ledger. */
@Component({
  selector: 'app-statement-table',
  imports: [NgScrollbar, HlmScrollAreaImports, RouterLink, HlmTableImports, MoneyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ng-scrollbar hlm orientation="horizontal">
      <table hlmTable>
        <thead hlmTHead>
          <tr hlmTr>
            <th hlmTh>{{ title() }}</th>
            <th hlmTh class="text-end">Amount</th>
          </tr>
        </thead>
        <tbody hlmTBody>
          @for (row of rows(); track row.id) {
            <tr hlmTr>
              <td hlmTd [style.padding-inline-start.rem]="0.5 + (row.level - 1) * 1.1" [class.font-medium]="!row.isPostable">
                <a class="hover:underline" [routerLink]="['/app/accounts/transactions/ledger', row.id]" [queryParams]="{ from: from(), to: to() }">{{ row.name }}</a>
              </td>
              <td hlmTd class="text-end tabular-nums" [class.font-medium]="!row.isPostable" [class.text-destructive]="row.amount < 0">
                {{ row.amount | money: '' : false }}
              </td>
            </tr>
          } @empty {
            <tr hlmTr><td hlmTd colspan="2" class="text-muted-foreground">Nothing in this period.</td></tr>
          }
          @for (row of extra(); track row.name) {
            <tr hlmTr>
              <td hlmTd class="font-medium">{{ row.name }}</td>
              <td hlmTd class="text-end font-medium tabular-nums" [class.text-destructive]="row.amount < 0">{{ row.amount | money: '' : false }}</td>
            </tr>
          }
        </tbody>
        <tfoot hlmTFoot>
          <tr hlmTr>
            <td hlmTd class="font-semibold">{{ totalLabel() }}</td>
            <td hlmTd class="text-end font-semibold tabular-nums">{{ total() | money }}</td>
          </tr>
        </tfoot>
      </table>
    </ng-scrollbar>
  `,
})
export class StatementTable {
  readonly title = input.required<string>();
  readonly rows = input.required<StatementRow[]>();
  /** Computed lines that are not accounts (e.g. profit of the year). */
  readonly extra = input<{ name: string; amount: number }[]>([]);
  readonly totalLabel = input.required<string>();
  readonly total = input.required<number>();
  readonly from = input<string | null>(null);
  readonly to = input<string | null>(null);
}
