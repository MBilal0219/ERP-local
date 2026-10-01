import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';

/** Single email field + submit (forgot password). Presentational. */
@Component({
  selector: 'app-email-request-form',
  imports: [ReactiveFormsModule, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './email-request-form.html',
})
export class EmailRequestForm {
  readonly pending = input(false);
  readonly submitLabel = input('Send reset link');
  readonly submitted = output<string>();

  protected readonly email = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] });
  protected readonly form = new FormGroup({ email: this.email });

  protected submit(): void {
    if (this.email.invalid) {
      this.email.markAsTouched();
      return;
    }
    this.submitted.emit(this.email.value.trim());
  }
}
