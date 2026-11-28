import { KeyValuePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEye, lucideEyeOff } from '@ng-icons/lucide';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputGroupImports } from '@spartan-ng/helm/input-group';

/**
 * Password input with show/hide toggle, composed from spartan field + input-group.
 * Presentational: the parent owns the FormControl and validators; `errors` maps validator key → message.
 */
@Component({
  selector: 'app-password-field',
  imports: [ReactiveFormsModule, KeyValuePipe, NgIcon, HlmFieldImports, HlmInputGroupImports],
  providers: [provideIcons({ lucideEye, lucideEyeOff })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './password-field.html',
})
export class PasswordField {
  readonly control = input.required<FormControl<string>>();
  readonly fieldId = input.required<string>();
  readonly label = input('Password');
  readonly autocomplete = input<'current-password' | 'new-password'>('current-password');
  readonly hint = input<string | null>(null);
  readonly errors = input<Record<string, string>>({ required: 'Enter your password.' });

  protected readonly visible = signal(false);

  protected toggle(): void {
    this.visible.update((v) => !v);
  }

  /** Keep the object order of `errors` in the template (KeyValuePipe sorts by default). */
  protected readonly keepOrder = () => 0;
}
