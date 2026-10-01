import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleAlert, lucideInbox, lucideSearchX } from '@ng-icons/lucide';
import { HlmEmptyImports } from '@spartan-ng/helm/empty';

/** Empty / error placeholder built on spartan `empty`. Actions (e.g. "Retry", "Invite user") are projected. */
@Component({
  selector: 'app-empty-state',
  imports: [NgIcon, HlmEmptyImports],
  providers: [provideIcons({ lucideInbox, lucideSearchX, lucideCircleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './empty-state.html',
})
export class EmptyState {
  readonly title = input.required<string>();
  readonly description = input<string | null>(null);
  readonly icon = input<'lucideInbox' | 'lucideSearchX' | 'lucideCircleAlert'>('lucideInbox');
}
