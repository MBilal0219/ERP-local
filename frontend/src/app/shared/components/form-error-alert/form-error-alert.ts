import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleAlert } from '@ng-icons/lucide';
import { HlmAlertImports } from '@spartan-ng/helm/alert';

/** Form-level error (e.g. ProblemDetails title). Icon + text, never color alone. Renders nothing when message is null. */
@Component({
  selector: 'app-form-error-alert',
  imports: [NgIcon, HlmAlertImports],
  providers: [provideIcons({ lucideCircleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'contents' },   // no box of its own: an empty alert must not take a gap slot in a flex form
  templateUrl: './form-error-alert.html',
})
export class FormErrorAlert {
  readonly message = input<string | null>(null);
  readonly title = input('Something went wrong');
}
