import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideRefreshCw } from '@ng-icons/lucide';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { AnimateIcon } from '../animated-icon/animate-icon';

/**
 * Shown on an edit page when the record changed on another screen while this one has unsaved edits
 * (live updates never overwrite what the user is typing). Reload = take the latest and drop the edits.
 */
@Component({
  selector: 'app-changed-elsewhere',
  imports: [AnimateIcon, NgIcon, HlmAlertImports, HlmButtonImports],
  providers: [provideIcons({ lucideRefreshCw })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'contents' },
  template: `
    @if (show()) {
      <div hlmAlert role="status">
        <ng-icon animate name="lucideRefreshCw" />
        <h4 hlmAlertTitle>Changed by someone else</h4>
        <div hlmAlertDescription class="flex flex-wrap items-center gap-3">
          <span>{{ what() }} was updated on another screen. Reload to see the latest — your unsaved changes here will be lost.</span>
          <button hlmBtn size="sm" variant="outline" type="button" (click)="reload.emit()">Reload</button>
        </div>
      </div>
    }
  `,
})
export class ChangedElsewhere {
  readonly show = input(false);
  readonly what = input('This record');
  readonly reload = output<void>();
}
