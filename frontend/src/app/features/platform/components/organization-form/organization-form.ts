import { ChangeDetectionStrategy, Component, effect, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { OrganizationDetails, SaveOrganization } from '../../data-access/platform.models';
import { FormSection } from '../../../../shared/components/form-section/form-section';

const text = (max: number) => new FormControl('', { nonNullable: true, validators: [Validators.maxLength(max)] });

/** Organization details form (create and edit). Presentational: emits the cleaned value. */
@Component({
  selector: 'app-organization-form',
  imports: [FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    HlmTextareaImports, FormErrorAlert,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './organization-form.html',
})
export class OrganizationForm {
  /** Existing record when editing; null when creating. */
  readonly value = input<OrganizationDetails | null>(null);
  readonly pending = input(false);
  readonly error = input<string | null>(null);
  readonly submitted = output<SaveOrganization>();
  readonly cancelled = output<void>();

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    legalName: text(200),
    contactName: text(200),
    email: new FormControl('', { nonNullable: true, validators: [Validators.email, Validators.maxLength(256)] }),
    phone: text(50),
    taxNumber: text(50),
    address: text(500),
    city: text(100),
    country: text(100),
    notes: text(2000),
  });

  constructor() {
    effect(() => {
      const v = this.value();
      if (!v) return;
      this.form.reset({
        name: v.name, legalName: v.legalName ?? '', contactName: v.contactName ?? '', email: v.email ?? '', phone: v.phone ?? '',
        taxNumber: v.taxNumber ?? '', address: v.address ?? '', city: v.city ?? '', country: v.country ?? '', notes: v.notes ?? '',
      });
    });
  }

  protected submit(): void {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const raw = this.form.getRawValue();
    const clean = (value: string) => value.trim() || null;
    this.submitted.emit({
      name: raw.name.trim(), legalName: clean(raw.legalName), contactName: clean(raw.contactName), email: clean(raw.email),
      phone: clean(raw.phone), taxNumber: clean(raw.taxNumber), address: clean(raw.address), city: clean(raw.city),
      country: clean(raw.country), notes: clean(raw.notes),
    });
  }
}
