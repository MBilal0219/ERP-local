import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { BranchStore } from '../../../../core/company/branch.store';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AccountSelect } from '../../components/account-select/account-select';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountOption, AccountType } from '../../data-access/accounts.models';
import { CHEQUE_VOUCHERS, daysBetween, today } from '../../util/accounts.util';

/** Accounts that are never the other side of a cheque. */
const MONEY: AccountType[] = ['Cash', 'Bank', 'ChequesInHand', 'IssuedCheques'];

/**
 * /app/accounts/cash-bank/cheques/new/:direction — record a cheque received (Dr Cheques in hand / Cr party) or issued
 * (Dr party / Cr Issued cheques). The bank moves only when the cheque clears.
 */
@Component({
  selector: 'app-cheque-form-page',
  imports: [
    ReactiveFormsModule, RouterLink, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmNativeSelectImports, HlmSpinnerImports,
    AccountSelect, EmptyState, FormErrorAlert, FormSection, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (kind(); as k) {
      <app-page-header [title]="k.label" [description]="k.hint">
        <button hlmBtn variant="outline" type="button" (click)="cancel()">Cancel</button>
        <button hlmBtn type="submit" form="cheque-form" [disabled]="pending()">
          @if (pending()) {
            <hlm-spinner />
          }
          Save cheque
        </button>
      </app-page-header>

      <form id="cheque-form" class="flex flex-col gap-4" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <app-form-error-alert [message]="error()" title="Could not save the cheque" />

        <app-form-section title="Cheque" [cols]="3">
          <div hlmField class="md:col-span-2" [attr.data-invalid]="(submitted() && !party()) || null">
            <label hlmFieldLabel for="cheque-party">{{ received() ? 'Received from' : 'Paid to' }}</label>
            <app-account-select inputId="cheque-party" [options]="partyOptions()" [value]="party()" (valueChange)="party.set($event)"
              [invalid]="submitted() && !party()" [placeholder]="received() ? 'Customer or party' : 'Vendor or party'" />
          </div>
          <div hlmField>
            <label hlmFieldLabel for="cheque-amount">Amount</label>
            <input hlmInput id="cheque-amount" type="number" min="0" step="0.01" class="text-end tabular-nums" formControlName="amount" />
            <hlm-field-error validator="required">Enter the amount.</hlm-field-error>
            <hlm-field-error validator="min">Enter the amount.</hlm-field-error>
          </div>

          <div hlmField>
            <label hlmFieldLabel for="cheque-no">Cheque no</label>
            <input hlmInput id="cheque-no" formControlName="chequeNo" autocomplete="off" inputmode="numeric" class="tabular-nums" />
            <hlm-field-error validator="required">Enter the cheque number.</hlm-field-error>
          </div>
          @if (received()) {
            <div hlmField class="md:col-span-2">
              <label hlmFieldLabel for="cheque-bank">Drawn on bank</label>
              <input hlmInput id="cheque-bank" formControlName="bankName" autocomplete="off" placeholder="HBL, Meezan, MCB…" list="cheque-banks" />
              <datalist id="cheque-banks">
                @for (b of bankNames; track b) {
                  <option [value]="b"></option>
                }
              </datalist>
              <hlm-field-error validator="required">Enter the bank the cheque is drawn on.</hlm-field-error>
            </div>
          } @else {
            <div hlmField class="md:col-span-2" [attr.data-invalid]="(submitted() && !bank()) || null">
              <label hlmFieldLabel for="cheque-our-bank">Our bank account</label>
              <app-account-select inputId="cheque-our-bank" [options]="bankOptions()" [value]="bank()" (valueChange)="bank.set($event)"
                [invalid]="submitted() && !bank()" placeholder="The account the cheque is drawn on" />
              @if (bankOptions().length === 0 && loaded()) {
                <p hlmFieldDescription>No bank account yet. <a routerLink="/app/accounts/cash-bank" class="underline">Add one in Cash &amp; bank</a>.</p>
              }
            </div>
          }

          <div hlmField>
            <label hlmFieldLabel for="cheque-date">Cheque date</label>
            <input hlmInput id="cheque-date" type="date" formControlName="chequeDate" />
            <p hlmFieldDescription [class.text-warning]="postDated() > 0">{{ dateHint() }}</p>
          </div>
          <div hlmField>
            <label hlmFieldLabel for="cheque-entry">{{ received() ? 'Date received' : 'Date issued' }}</label>
            <input hlmInput id="cheque-entry" type="date" formControlName="entryDate" />
            <hlm-field-error validator="required">Enter the date.</hlm-field-error>
          </div>
          @if (branches().length > 1) {
            <div hlmField>
              <label hlmFieldLabel for="cheque-branch">Branch</label>
              <hlm-native-select selectId="cheque-branch" formControlName="branchId">
                @for (b of branches(); track b.id) {
                  <option hlmNativeSelectOption [value]="b.id">{{ b.name }}</option>
                }
              </hlm-native-select>
            </div>
          }
        </app-form-section>

        <app-form-section title="Notes" [cols]="3">
          <div hlmField>
            <label hlmFieldLabel for="cheque-ref">Reference <span class="text-muted-foreground font-normal">(optional)</span></label>
            <input hlmInput id="cheque-ref" formControlName="reference" autocomplete="off" placeholder="Invoice or bill no" />
          </div>
          <div hlmField class="md:col-span-2">
            <label hlmFieldLabel for="cheque-narration">Narration <span class="text-muted-foreground font-normal">(optional)</span></label>
            <input hlmInput id="cheque-narration" formControlName="narration" autocomplete="off" />
          </div>
        </app-form-section>
      </form>
    } @else {
      <app-empty-state icon="lucideCircleAlert" title="Unknown cheque type" />
    }
  `,
})
export class ChequeFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly branchStore = inject(BranchStore);

  readonly direction = input.required<string>();

  protected readonly kind = computed(() => CHEQUE_VOUCHERS.find((k) => k.direction === this.direction()) ?? null);
  protected readonly received = computed(() => this.kind()?.direction === 'received');
  protected readonly branches = this.branchStore.branches;
  /** Common Pakistani banks, offered while typing; any name is accepted. */
  protected readonly bankNames = [
    'Allied Bank', 'Askari Bank', 'Bank Alfalah', 'Bank Al Habib', 'BankIslami', 'Faysal Bank', 'Habib Bank (HBL)', 'Habib Metro',
    'JS Bank', 'MCB Bank', 'Meezan Bank', 'National Bank (NBP)', 'Soneri Bank', 'Standard Chartered', 'Bank of Punjab', 'United Bank (UBL)',
  ];
  private readonly options = signal<AccountOption[]>([]);
  protected readonly loaded = signal(false);
  protected readonly party = signal<string | null>(null);
  protected readonly bank = signal<string | null>(null);
  protected readonly submitted = signal(false);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Parties first (customers, vendors…), then any other account (a loan, an expense paid by cheque). */
  protected readonly partyOptions = computed(() => {
    const list = this.options().filter((o) => !MONEY.includes(o.type));
    return [...list.filter((o) => o.partyId), ...list.filter((o) => !o.partyId)];
  });
  protected readonly bankOptions = computed(() => this.options().filter((o) => o.type === 'Bank'));

  protected readonly form = new FormGroup({
    amount: new FormControl<number | null>(null, { validators: [Validators.required, Validators.min(0.01)] }),
    chequeNo: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(30)] }),
    bankName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(150)] }),
    chequeDate: new FormControl(today(), { nonNullable: true, validators: [Validators.required] }),
    entryDate: new FormControl(today(), { nonNullable: true, validators: [Validators.required] }),
    branchId: new FormControl('', { nonNullable: true }),
    reference: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    narration: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
  });

  private readonly dates = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  /** Days the cheque date is after the entry date (post-dated cheque). */
  protected readonly postDated = computed(() => {
    const v = this.dates();
    return v.chequeDate && v.entryDate ? daysBetween(v.entryDate, v.chequeDate) : 0;
  });
  protected readonly dateHint = computed(() => {
    const days = this.postDated();
    if (days > 0) return `Post-dated: ${days} ${days === 1 ? 'day' : 'days'} after the ${this.received() ? 'date received' : 'date issued'}`;
    return 'The date written on the cheque';
  });

  constructor() {
    effect(() => {
      const received = this.received();
      const bankName = this.form.controls.bankName;
      bankName.setValidators(received ? [Validators.required, Validators.maxLength(150)] : [Validators.maxLength(150)]);
      bankName.updateValueAndValidity({ emitEvent: false });
    });
    effect(() => {
      const branch = this.branchStore.forNewRecords();
      if (branch) this.form.controls.branchId.setValue(branch.id);
    });
    liveRefresh([LiveTopics.accounts, LiveTopics.parties], () => this.loadOptions());
    void this.loadOptions();
  }

  protected async save(): Promise<void> {
    const k = this.kind();
    if (!k || this.pending()) return;
    this.submitted.set(true);
    this.error.set(null);
    if (this.form.invalid || !this.party() || (!this.received() && !this.bank())) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    this.pending.set(true);
    try {
      const saved = await firstValueFrom(this.api.saveCheque(k.direction, {
        branchId: v.branchId || null, accountId: this.party()!, chequeNo: v.chequeNo.trim(), chequeDate: v.chequeDate, entryDate: v.entryDate,
        amount: v.amount!, narration: v.narration.trim() || null, reference: v.reference.trim() || null,
        ...(this.received() ? { bankName: v.bankName.trim() } : { bankAccountId: this.bank()! }),
      }));
      toast.success(`Cheque ${saved.chequeNo} saved · ${saved.voucherNo}`);
      await this.router.navigate(['/app/accounts/cash-bank/cheques', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected cancel(): void {
    void this.router.navigate(['/app/accounts/cash-bank/cheques']);
  }

  private async loadOptions(): Promise<void> {
    try {
      this.options.set(await firstValueFrom(this.api.options()));
      this.loaded.set(true);
      const banks = this.bankOptions();
      if (!this.bank() && banks.length === 1) this.bank.set(banks[0].id);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
