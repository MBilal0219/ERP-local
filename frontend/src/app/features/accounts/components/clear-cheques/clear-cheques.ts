import { ChangeDetectionStrategy, Component, computed, effect, inject, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountOption, ChequeRow } from '../../data-access/accounts.models';
import { AccountSelect } from '../account-select/account-select';
import { chequeStatus, today } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

/**
 * Clear several cheques on one bank statement date (eas-accounts "cheque clearance"): the waiting cheques dated on or
 * before that day, ticked; each still gets its own voucher, all or none.
 */
@Component({
  selector: 'app-clear-cheques',
  imports: [AppDatePicker, NgScrollbar, HlmScrollAreaImports, 
    HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AccountSelect, AppDatePipe, FormErrorAlert, MoneyPipe, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h2 hlmCardTitle>Clear cheques together</h2>
        <p hlmCardDescription>Tick the cheques on the bank statement. Each one gets its own voucher.</p>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" title="Could not clear the cheques" />
        <div class="grid gap-4 md:grid-cols-3">
          <div hlmField>
            <label hlmFieldLabel for="clear-date">Statement date</label>
            <app-date-picker inputId="clear-date" [value]="date()" (valueChange)="date.set($event)" />
          </div>
          @if (needsBank()) {
            <div hlmField class="md:col-span-2" [attr.data-invalid]="(tried() && !bank()) || null">
              <label hlmFieldLabel for="clear-bank">Received cheques cleared into</label>
              <app-account-select inputId="clear-bank" [options]="banks()" [value]="bank()" (valueChange)="bank.set($event)" [invalid]="tried() && !bank()"
                placeholder="Our bank account" />
            </div>
          }
        </div>

        @if (rows(); as list) {
          <ng-scrollbar hlm orientation="auto" class="max-h-96">
            <table hlmTable>
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh class="w-10"><hlm-checkbox inputId="clear-all" [checked]="allTicked()" (checkedChange)="tickAll($event)" aria-label="Tick all" /></th>
                  <th hlmTh>Cheque date</th><th hlmTh>Cheque no</th><th hlmTh>Party</th><th hlmTh>Bank</th><th hlmTh>Status</th>
                  <th hlmTh class="text-end">Amount</th>
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (r of list; track r.id) {
                  <tr hlmTr class="cursor-pointer" (click)="toggle(r.id)">
                    <td hlmTd (click)="$event.stopPropagation()">
                      <hlm-checkbox [inputId]="'clear-' + r.id" [checked]="ticked().has(r.id)" (checkedChange)="toggle(r.id)" [aria-label]="'Tick cheque ' + r.chequeNo" />
                    </td>
                    <td hlmTd>{{ r.chequeDate | appDate }}</td>
                    <td hlmTd class="tabular-nums">{{ r.chequeNo }}</td>
                    <td hlmTd>{{ r.accountName }}</td>
                    <td hlmTd>{{ r.bankAccountName ?? r.bankName }}</td>
                    <td hlmTd><app-status-badge [variant]="status(r).variant" [text]="status(r).label" /></td>
                    <td hlmTd class="text-end tabular-nums">{{ r.direction === 'Issued' ? '−' : '' }}{{ r.amount | money: '' : false }}</td>
                  </tr>
                } @empty {
                  <tr hlmTr><td hlmTd colspan="7" class="text-muted-foreground py-6 text-center">No waiting cheque dated on or before this day.</td></tr>
                }
              </tbody>
            </table>
          </ng-scrollbar>
        } @else {
          <div hlmSkeleton class="h-32 w-full" aria-busy="true"></div>
        }

        <div class="flex flex-wrap items-center gap-2">
          <button hlmBtn type="button" [disabled]="pending() || ticked().size === 0" (click)="submit()">
            @if (pending()) {
              <hlm-spinner />
            }
            Clear {{ ticked().size || '' }} {{ ticked().size === 1 ? 'cheque' : 'cheques' }}
          </button>
          <button hlmBtn variant="outline" type="button" (click)="closed.emit()">Close</button>
          @if (ticked().size) {
            <span class="text-muted-foreground text-sm tabular-nums">In {{ totals().in | money }} · out {{ totals().out | money }}</span>
          }
        </div>
      </div>
    </section>
  `,
})
export class ClearCheques {
  private readonly api = inject(AccountsApi);

  readonly done = output<number>();
  readonly closed = output<void>();

  protected readonly status = (r: ChequeRow) => chequeStatus(r.status);
  protected readonly date = signal(today());
  protected readonly rows = signal<ChequeRow[] | null>(null);
  protected readonly ticked = signal<ReadonlySet<string>>(new Set());
  private readonly options = signal<AccountOption[]>([]);
  protected readonly bank = signal<string | null>(null);
  protected readonly tried = signal(false);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly banks = computed(() => this.options().filter((o) => o.type === 'Bank'));
  private readonly chosen = computed(() => (this.rows() ?? []).filter((r) => this.ticked().has(r.id)));
  /** A received cheque never deposited needs to be told which bank it cleared into. */
  protected readonly needsBank = computed(() => this.chosen().some((r) => r.direction === 'Received' && !r.bankAccountId));
  protected readonly allTicked = computed(() => !!this.rows()?.length && this.ticked().size === this.rows()!.length);
  protected readonly totals = computed(() => {
    const list = this.chosen();
    const sum = (d: string) => list.filter((r) => r.direction === d).reduce((t, r) => t + r.amount, 0);
    return { in: sum('Received'), out: sum('Issued') };
  });

  constructor() {
    effect(() => void this.load(this.date()));
    void firstValueFrom(this.api.options(['Bank'])).then((o) => {
      this.options.set(o);
      if (o.length === 1) this.bank.set(o[0].id);
    }).catch((e) => this.error.set(problemMessage(e)));
  }

  protected toggle(id: string): void {
    this.ticked.update((set) => {
      const next = new Set(set);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  protected tickAll(on: boolean): void {
    this.ticked.set(new Set(on ? (this.rows() ?? []).map((r) => r.id) : []));
  }

  protected async submit(): Promise<void> {
    this.tried.set(true);
    this.error.set(null);
    if (this.needsBank() && !this.bank()) return;
    this.pending.set(true);
    try {
      const { cleared } = await firstValueFrom(this.api.clearCheques([...this.ticked()], this.date(), this.needsBank() ? this.bank() : null));
      toast.success(`${cleared} ${cleared === 1 ? 'cheque' : 'cheques'} cleared`);
      this.done.emit(cleared);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  private async load(date: string): Promise<void> {
    this.rows.set(null);
    this.ticked.set(new Set());
    try {
      const register = await firstValueFrom(this.api.cheques({
        direction: '', status: '', pending: true, dueFrom: '', dueTo: date, search: '', page: 1, pageSize: 200,
      }));
      this.rows.set(register.page.items);
    } catch (error) {
      this.error.set(problemMessage(error));
      this.rows.set([]);
    }
  }
}
