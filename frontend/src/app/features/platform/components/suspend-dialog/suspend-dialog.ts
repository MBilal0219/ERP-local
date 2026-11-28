import { ChangeDetectionStrategy, Component, effect, input, output } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';

/** Asks for a suspension reason (stored and shown to EAS staff). Every member is locked out on their next request. */
@Component({
  selector: 'app-suspend-dialog',
  imports: [ReactiveFormsModule, HlmButtonImports, HlmDialogImports, HlmFieldImports, HlmSpinnerImports, HlmTextareaImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './suspend-dialog.html',
})
export class SuspendDialog {
  readonly open = input(false);
  readonly tenantName = input('');
  readonly pending = input(false);
  readonly confirmed = output<string>();
  readonly closed = output<void>();

  protected readonly reason = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(500)] });

  constructor() {
    effect(() => {
      if (this.open()) this.reason.reset();
    });
  }

  protected submit(): void {
    if (this.reason.invalid) return this.reason.markAsTouched();
    this.confirmed.emit(this.reason.value.trim());
  }

  protected onState(state: string): void {
    if (state === 'closed') this.closed.emit();
  }
}
