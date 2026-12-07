import { ChangeDetectionStrategy, Component, input, output, signal, model } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { PasswordField } from '../../../../shared/components/password-field/password-field';
import { NEW_PASSWORD_ERRORS, NEW_PASSWORD_HINT, passwordClasses, passwordsMatch } from '../../../../shared/validators/password.validators';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { BranchChecklist } from '../../../company/branches/components/branch-checklist/branch-checklist';
import { Branch } from '../../../company/branches/data-access/branches.api';
import { CreateUser, InviteUser, Role } from '../../data-access/settings.models';
import { RoleChecklist } from '../role-checklist/role-checklist';
import { FormSection } from '../../../../shared/components/form-section/form-section';

/** Invite a user by email with initial roles (M03 §6). Existing EAS accounts join after entering their password. */
@Component({
  selector: 'app-invite-user-form',
  imports: [FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    BranchChecklist, FormErrorAlert, PasswordField, RoleChecklist,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './invite-user-form.html',
})
export class InviteUserForm {
  readonly roles = input.required<Role[]>();
  readonly branches = input<Branch[]>([]);
  readonly pending = input(false);
  readonly error = input<string | null>(null);
  readonly submitted = output<InviteUser>();
  /** Set password now: the login is created at once (D11). */
  readonly created = output<CreateUser>();
  readonly cancelled = output<void>();

  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly branchIds = signal<ReadonlySet<string>>(new Set());
  protected readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    fullName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
  });

  /** How they get access; the page shows it on its Save button. */
  readonly mode = model<'invite' | 'password'>('invite');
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

  protected submit(): void {
    const setsSecret = this.mode() === 'password';
    const name = this.form.controls.fullName;
    if (setsSecret && !name.value.trim()) name.setErrors({ required: true });
    if (setsSecret && this.secret.invalid) this.secret.markAllAsTouched();
    if (setsSecret && (this.secret.invalid || this.form.invalid)) return this.form.markAllAsTouched();
    if (this.form.invalid) return this.form.markAllAsTouched();
    const { email, fullName } = this.form.getRawValue();
    const body = { email: email.trim(), fullName: fullName.trim() || null, roleIds: [...this.selected()], branchIds: [...this.branchIds()] };
    if (setsSecret) this.created.emit({ ...body, fullName: fullName.trim(), password: this.secret.controls.password.value });
    else this.submitted.emit(body);
  }
}
