import { ChangeDetectionStrategy, Component, computed, effect, input, model, output, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { PasswordField } from '../../../../shared/components/password-field/password-field';
import { NEW_PASSWORD_ERRORS, NEW_PASSWORD_HINT, passwordClasses, passwordsMatch } from '../../../../shared/validators/password.validators';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { CreateTenant, TenantDetails } from '../../data-access/platform.models';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

const CODE = /^(?=.{3,64}$)[a-z0-9]+(-[a-z0-9]+)*$/;

/**
 * Tenant form (create and edit). The organization is picked from a searchable dropdown that can also create one
 * on the spot. On create, name and code are suggested from the organization. Code and owner are fixed after creation.
 */
@Component({
  selector: 'app-tenant-form',
  imports: [AppDatePicker, FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    EntitySelect, FormErrorAlert, PasswordField,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-form.html',
})
export class TenantForm {
  readonly organizations = input.required<EntityOption[]>();
  readonly organizationId = model<string | null>(null);
  /** Existing tenant when editing; null when creating. */
  readonly value = input<TenantDetails | null>(null);
  readonly pending = input(false);
  readonly creatingOrganization = input(false);
  readonly error = input<string | null>(null);
  readonly submitted = output<CreateTenant>();
  readonly createOrganization = output<string>();
  readonly cancelled = output<void>();

  protected readonly editing = computed(() => this.value() !== null);
  protected readonly organizationTouched = signal(false);
  protected readonly organizationMissing = computed(() => this.organizationTouched() && !this.organizationId());
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    code: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(CODE)] }),
    ownerEmail: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    ownerFullName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    maxUsers: new FormControl<number | null>(null, { validators: [Validators.min(1)] }),
    supportExpiresOn: new FormControl('', { nonNullable: true }),
  });
  protected readonly ownerAccess = signal<'invite' | 'password'>('invite');
  protected readonly passwordErrors = NEW_PASSWORD_ERRORS;
  protected readonly passwordHint = NEW_PASSWORD_HINT;
  protected readonly confirmErrors = { required: 'Repeat the password.', mismatch: 'Passwords do not match.' };
  protected readonly secret = new FormGroup(
    {
      password: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(10), Validators.maxLength(200), passwordClasses] }),
      confirm: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    },
    { validators: passwordsMatch() },
  );
  private nameTouched = false;
  private codeTouched = false;

  constructor() {
    effect(() => {
      const t = this.value();
      if (!t) return;
      this.form.reset({ name: t.name, code: t.code, ownerEmail: t.owner?.email ?? '', ownerFullName: t.owner?.fullName ?? '', maxUsers: t.maxUsers, supportExpiresOn: t.supportExpiresOn ?? '' });
      for (const key of ['code', 'ownerEmail', 'ownerFullName'] as const) this.form.controls[key].disable();
    });
    // Create: picking an organization suggests the tenant name (and code) until the user types their own.
    effect(() => {
      const id = this.organizationId();
      const label = untracked(() => this.organizations().find((o) => o.id === id)?.label);
      if (label && !this.nameTouched && untracked(() => !this.editing())) this.form.controls.name.setValue(label);
    });
    this.form.controls.name.valueChanges.subscribe((name) => {
      if (!this.codeTouched && this.form.controls.code.enabled) this.form.controls.code.setValue(slug(name), { emitEvent: false });
    });
  }

  protected markTouched(field: 'name' | 'code'): void {
    if (field === 'name') this.nameTouched = true;
    else this.codeTouched = true;
  }

  protected submit(): void {
    this.organizationTouched.set(true);
    const organizationId = this.organizationId();
    const setsSecret = !this.editing() && this.ownerAccess() === 'password';
    if (setsSecret && this.secret.invalid) this.secret.markAllAsTouched();
    if (this.form.invalid || !organizationId || (setsSecret && this.secret.invalid)) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    this.submitted.emit({
      organizationId, name: v.name.trim(), code: v.code, ownerEmail: v.ownerEmail.trim(), ownerFullName: v.ownerFullName.trim() || null,
      ownerPassword: setsSecret ? this.secret.controls.password.value : null,
      limits: {
        maxUsers: v.maxUsers, supportExpiresOn: v.supportExpiresOn || null,
        maxPlazas: this.value()?.maxPlazas ?? null, maxUnits: this.value()?.maxUnits ?? null, planCode: this.value()?.planCode ?? null,
      },
    });
  }
}

function slug(value: string): string {
  return value.toLowerCase().normalize('NFKD').replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 64);
}
