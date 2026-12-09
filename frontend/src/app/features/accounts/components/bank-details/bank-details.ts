import { ChangeDetectionStrategy, Component, model } from '@angular/core';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { FormSection } from '../../../../shared/components/form-section/form-section';

/** Where a bank account is kept (module 04). The bank's own name is the account title. */
export interface BankDetails {
  bankBranch: string | null;
  bankAccountNo: string | null;
  iban: string | null;
}

export const EMPTY_BANK: BankDetails = { bankBranch: null, bankAccountNo: null, iban: null };

/** The bank details section of the sub account and account forms; shown for bank accounts only. */
@Component({
  selector: 'app-bank-details',
  imports: [FormSection, HlmFieldImports, HlmInputImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-form-section title="Bank details" description="Printed on cheques and payment advice. All optional." [cols]="4">
      <div hlmField>
        <label hlmFieldLabel for="bank-branch">Bank branch</label>
        <input hlmInput id="bank-branch" autocomplete="off" placeholder="e.g. Mall Road, Lahore" maxlength="150"
          [value]="value().bankBranch ?? ''" (input)="set('bankBranch', $event)" />
      </div>
      <div hlmField>
        <label hlmFieldLabel for="bank-account-no">Account number</label>
        <input hlmInput id="bank-account-no" autocomplete="off" inputmode="numeric" maxlength="40"
          [value]="value().bankAccountNo ?? ''" (input)="set('bankAccountNo', $event)" />
      </div>
      <div hlmField class="md:col-span-2">
        <label hlmFieldLabel for="bank-iban">IBAN</label>
        <input hlmInput id="bank-iban" autocomplete="off" class="font-mono uppercase" placeholder="PK36SCBL0000001123456702" maxlength="40"
          [value]="value().iban ?? ''" (input)="set('iban', $event)" />
      </div>
    </app-form-section>
  `,
})
export class BankDetailsSection {
  readonly value = model<BankDetails>(EMPTY_BANK);

  protected set(key: keyof BankDetails, event: Event): void {
    const text = (event.target as HTMLInputElement).value.trim();
    this.value.update((v) => ({ ...v, [key]: text || null }));
  }
}
