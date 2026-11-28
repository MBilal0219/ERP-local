import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { PasswordField } from '../../../../shared/components/password-field/password-field';
import {
  NEW_PASSWORD_ERRORS,
  NEW_PASSWORD_HINT,
  passwordClasses,
  passwordsMatch,
} from '../../../../shared/validators/password.validators';

export interface NewPassword {
  fullName: string | null;
  password: string;
}

/**
 * Choose a new password (+ full name when `askFullName`). Used by accept-invite (sign-up pattern)
 * and reset-password. Presentational: emits values, the page submits.
 */
@Component({
  selector: 'app-set-password-form',
  imports: [ReactiveFormsModule, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './set-password-form.html',
})
export class SetPasswordForm {
  readonly askFullName = input(false);
  readonly email = input<string | null>(null);
  readonly pending = input(false);
  readonly submitLabel = input('Save password');
  readonly submitted = output<NewPassword>();

  protected readonly passwordErrors = NEW_PASSWORD_ERRORS;
  protected readonly passwordHint = NEW_PASSWORD_HINT;
  protected readonly confirmErrors = { required: 'Repeat your password.', mismatch: 'Passwords do not match.' };

  protected readonly form = new FormGroup(
    {
      fullName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
      password: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.minLength(10), Validators.maxLength(200), passwordClasses],
      }),
      confirm: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    },
    { validators: passwordsMatch() },
  );

  protected submit(): void {
    const fullName = this.form.controls.fullName.value.trim();
    if (this.askFullName() && !fullName) {
      this.form.controls.fullName.setErrors({ required: true });
    }
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.submitted.emit({ fullName: this.askFullName() ? fullName : null, password: this.form.controls.password.value });
  }
}
