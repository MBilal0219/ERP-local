import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountOption, BounceChargesTo, Cheque, ChequeAction, ChequeActionBody } from '../../data-access/accounts.models';
import { AccountSelect } from '../account-select/account-select';
import { today } from '../../util/accounts.util';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

/** Reasons banks give for returning a cheque (as kept in eas-accounts); "Other" asks for the words. */
export const BOUNCE_REASONS = [
  'Insufficient funds', 'Signature differs', 'Payment stopped by drawer', 'Account closed', 'Amount in words and figures differ',
  'Overwriting or alteration', 'Stale or post-dated', 'Other',
];

const DONE: Record<ChequeAction, string> = {
  Deposit: 'marked deposited', Clear: 'cleared', Bounce: 'marked bounced', Endorse: 'endorsed', Cancel: 'cancelled',
};

interface ActionText { title: string; description: string; button: string; destructive?: boolean }

/** One step of a cheque's life, asked inline on the cheque page: deposit, clear, bounce, endorse or cancel. */
@Component({
  selector: 'app-cheque-action-form',
  imports: [AppDatePicker, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSpinnerImports, AccountSelect, FormErrorAlert, MoneyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let c = cheque();
    @let t = text();
    <section hlmCard>
      <div hlmCardHeader>
        <h2 hlmCardTitle>{{ t.title }}</h2>
        <p hlmCardDescription>{{ t.description }}</p>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" [title]="'Could not ' + t.button.toLowerCase()" />
        <div class="grid gap-4 md:grid-cols-3">
          <div hlmField>
            <label hlmFieldLabel for="action-date">Date</label>
            <app-date-picker inputId="action-date" [value]="date()" [min]="minDate()" (valueChange)="date.set($event)" />
          </div>

          @if (needsBank()) {
            <div hlmField class="md:col-span-2" [attr.data-invalid]="(tried() && !bank()) || null">
              <label hlmFieldLabel for="action-bank">{{ action() === 'Deposit' ? 'Deposited to' : action() === 'Clear' ? 'Cleared into' : 'Charges taken from' }}</label>
              <app-account-select inputId="action-bank" [options]="banks()" [value]="bank()" (valueChange)="bank.set($event)" [invalid]="tried() && !bank()"
                placeholder="Our bank account" />
            </div>
          }

          @if (action() === 'Endorse') {
            <div hlmField class="md:col-span-2" [attr.data-invalid]="(tried() && !to()) || null">
              <label hlmFieldLabel for="action-to">Passed on to</label>
              <app-account-select inputId="action-to" [options]="parties()" [value]="to()" (valueChange)="to.set($event)" [invalid]="tried() && !to()"
                placeholder="Vendor or party" />
            </div>
          }

          @if (action() === 'Bounce') {
            <div hlmField class="md:col-span-2">
              <label hlmFieldLabel for="action-reason">Reason</label>
              <app-select selectId="action-reason" [value]="reasonPick()" (valueChange)="reasonPick.set($any($event) ?? '')">
                @for (r of reasons; track r) {
                  <app-option [value]="r">{{ r }}</app-option>
                }
              </app-select>
            </div>
            @if (reasonPick() === 'Other') {
              <div hlmField class="md:col-span-3" [attr.data-invalid]="(tried() && !reasonText().trim()) || null">
                <label hlmFieldLabel for="action-reason-text">What the bank said</label>
                <input hlmInput id="action-reason-text" maxlength="200" autocomplete="off" [value]="reasonText()" (input)="reasonText.set($any($event.target).value)" />
              </div>
            }
            <div hlmField>
              <label hlmFieldLabel for="action-charges">Bank charges <span class="text-muted-foreground font-normal">(if any)</span></label>
              <input hlmInput id="action-charges" type="number" min="0" step="0.01" class="text-end tabular-nums" [value]="charges() ?? ''"
                (input)="charges.set(num($event))" />
            </div>
            @if (charges()) {
              <div hlmField>
                <label hlmFieldLabel for="action-charges-to">Charges paid by</label>
                <app-select selectId="action-charges-to" [value]="chargesTo()" (valueChange)="chargesTo.set($any($event))">
                  <app-option value="Party">{{ c.accountName }} (added to their account)</app-option>
                  <app-option value="Expense">Us (bank charges expense)</app-option>
                </app-select>
              </div>
            }
          }

          @if (action() === 'Cancel') {
            <div hlmField class="md:col-span-2" [attr.data-invalid]="(tried() && !reasonText().trim()) || null">
              <label hlmFieldLabel for="action-cancel-reason">Reason</label>
              <input hlmInput id="action-cancel-reason" maxlength="200" autocomplete="off" [value]="reasonText()" (input)="reasonText.set($any($event.target).value)"
                [placeholder]="c.direction === 'Received' ? 'Returned to the party, wrong entry…' : 'Torn, wrong amount…'" />
            </div>
          }
        </div>
        <div class="flex flex-wrap items-center gap-2">
          <button hlmBtn [variant]="t.destructive ? 'destructive' : 'default'" type="button" [disabled]="pending()" (click)="submit()">
            @if (pending()) {
              <hlm-spinner />
            }
            {{ t.button }}
          </button>
          <button hlmBtn variant="outline" type="button" (click)="closed.emit()">Cancel</button>
          <span class="text-muted-foreground text-sm">{{ c.amount | money }}</span>
        </div>
      </div>
    </section>
  `,
})
export class ChequeActionForm {
  private readonly api = inject(AccountsApi);

  readonly cheque = input.required<Cheque>();
  readonly action = input.required<ChequeAction>();
  readonly done = output<Cheque>();
  readonly closed = output<void>();

  protected readonly reasons = BOUNCE_REASONS;
  private readonly options = signal<AccountOption[]>([]);
  protected readonly date = signal(today());
  protected readonly bank = signal<string | null>(null);
  protected readonly to = signal<string | null>(null);
  protected readonly reasonPick = signal(BOUNCE_REASONS[0]);
  protected readonly reasonText = signal('');
  protected readonly charges = signal<number | null>(null);
  protected readonly chargesTo = signal<BounceChargesTo>('Party');
  protected readonly tried = signal(false);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly banks = computed(() => this.options().filter((o) => o.type === 'Bank'));
  protected readonly parties = computed(() => {
    const list = this.options().filter((o) => !['Cash', 'Bank', 'ChequesInHand', 'IssuedCheques'].includes(o.type) && o.id !== this.cheque().accountId);
    return [...list.filter((o) => o.partyId), ...list.filter((o) => !o.partyId)];
  });
  /** Deposit / clear need a date on or after the cheque's own date; everything else after it was recorded. */
  protected readonly minDate = computed(() => {
    const c = this.cheque();
    return this.action() === 'Deposit' || this.action() === 'Clear' ? (c.chequeDate > c.entryDate ? c.chequeDate : c.entryDate) : c.entryDate;
  });
  /** A received cheque names our bank when deposited or cleared, and for bounce charges when it was never deposited. */
  protected readonly needsBank = computed(() => {
    const c = this.cheque();
    if (c.direction !== 'Received') return false;
    const a = this.action();
    return a === 'Deposit' || a === 'Clear' || (a === 'Bounce' && !!this.charges() && !c.bankAccountId);
  });

  protected readonly text = computed<ActionText>(() => {
    const c = this.cheque();
    const received = c.direction === 'Received';
    switch (this.action()) {
      case 'Deposit': return { title: `Deposit cheque ${c.chequeNo}`, description: 'Marks it as taken to the bank. Nothing is posted until it clears.', button: 'Mark deposited' };
      case 'Clear': return received
        ? { title: `Clear cheque ${c.chequeNo}`, description: 'The money reaches our bank: Dr bank, Cr cheques in hand.', button: 'Mark cleared' }
        : { title: `Clear cheque ${c.chequeNo}`, description: `${c.bankName} paid it: Dr issued cheques, Cr bank.`, button: 'Mark cleared' };
      case 'Bounce': return received
        ? { title: `Cheque ${c.chequeNo} bounced`, description: `${c.accountName} owes the amount again: Dr party, Cr cheques in hand.`, button: 'Mark bounced', destructive: true }
        : { title: `Cheque ${c.chequeNo} bounced`, description: `We owe ${c.accountName} again: Dr issued cheques, Cr party.`, button: 'Mark bounced', destructive: true };
      case 'Endorse': return { title: `Endorse cheque ${c.chequeNo}`, description: 'Pass it on to a vendor as payment: Dr vendor, Cr cheques in hand.', button: 'Endorse' };
      default: return {
        title: `Cancel cheque ${c.chequeNo}`, description: `Reverses ${c.voucherNo}; both vouchers stay in the books.`, button: 'Cancel cheque', destructive: true,
      };
    }
  });

  constructor() {
    effect(() => {
      this.action();
      const c = this.cheque();
      untracked(() => {
        this.date.set(today() < this.minDate() ? this.minDate() : today());
        this.bank.set(c.bankAccountId);
        this.error.set(null);
        this.tried.set(false);
      });
    });
    void firstValueFrom(this.api.options())
      .then((o) => {
        this.options.set(o);
        if (!this.bank() && this.banks().length === 1) this.bank.set(this.banks()[0].id);
      })
      .catch((e) => this.error.set(problemMessage(e)));
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value > 0 ? value : null;
  }

  protected async submit(): Promise<void> {
    if (this.pending()) return;
    this.tried.set(true);
    this.error.set(null);
    const a = this.action();
    const reason = a === 'Bounce' ? (this.reasonPick() === 'Other' ? this.reasonText().trim() : this.reasonPick()) : this.reasonText().trim();
    if ((this.needsBank() && !this.bank()) || (a === 'Endorse' && !this.to()) || ((a === 'Bounce' || a === 'Cancel') && !reason)) return;
    const body: ChequeActionBody = {
      date: this.date(), bankAccountId: this.needsBank() ? this.bank() : null, toAccountId: a === 'Endorse' ? this.to() : null,
      reason: reason || null, charges: a === 'Bounce' ? this.charges() : null, chargesTo: a === 'Bounce' && this.charges() ? this.chargesTo() : null,
    };
    this.pending.set(true);
    try {
      const saved = await firstValueFrom(this.api.chequeAction(this.cheque().id, a, body));
      toast.success(`Cheque ${saved.chequeNo} ${DONE[a]}`);
      this.done.emit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
