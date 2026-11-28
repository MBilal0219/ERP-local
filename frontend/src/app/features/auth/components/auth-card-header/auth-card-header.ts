import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';

/** Title + description block used at the top of every auth card. */
@Component({
  selector: 'app-auth-card-header',
  imports: [HlmCardImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './auth-card-header.html',
})
export class AuthCardHeader {
  readonly title = input.required<string>();
  readonly description = input<string | null>(null);
}
