import { ChangeDetectionStrategy, Component, effect, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { PasswordField } from '../../../../shared/components/password-field/password-field';

export interface Credentials {
  email: string;
  password: string;
}

/**
 * Email + password form (spartan sign-in pattern). Presentational: emits credentials, the page submits.
 * `lockedEmail` pre-fills and locks the email (existing-user invite acceptance).
 */
@Component({
  selector: 'app-login-form',
  imports: [ReactiveFormsModule, RouterLink, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login-form.html',
})
export class LoginForm {
  readonly pending = input(false);
  readonly lockedEmail = input<string | null>(null);
  readonly submitLabel = input('Sign in');
  readonly showForgotLink = input(true);
  readonly submitted = output<Credentials>();

  protected readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  constructor() {
    effect(() => {
      const email = this.lockedEmail();
      if (email) {
        this.form.controls.email.setValue(email);
        this.form.controls.email.disable();
      }
    });
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { email, password } = this.form.getRawValue();
    this.submitted.emit({ email: email.trim(), password });
  }
}
