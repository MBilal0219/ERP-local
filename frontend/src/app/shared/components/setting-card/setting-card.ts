import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon } from '@ng-icons/core';

let nextId = 0;

/**
 * One setting as a card: an icon tile, the title and what it does, and its control (switch, number…) on the right,
 * as the setting cards of eas-accounts. Extra content (inputs that belong to the setting) goes in the `[body]` slot.
 */
@Component({
  selector: 'app-setting-card',
  imports: [NgIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <div class="bg-card shadow-card h-full rounded-2xl border p-4 transition-colors duration-150"
      [class]="(muted() ? 'opacity-60 ' : '') + (active() ? 'border-primary/50 bg-primary/[0.03]' : 'border-primary/15')">
      <div class="grid grid-cols-[3rem_minmax(0,1fr)_auto] items-center gap-3">
        <span class="bg-primary/10 text-primary flex size-12 items-center justify-center rounded-2xl" aria-hidden="true">
          <ng-icon [name]="icon()" size="20" />
        </span>
        <div class="flex min-w-0 flex-col gap-0.5">
          <h3 class="leading-tight font-semibold" [id]="titleId">{{ title() }}</h3>
          @if (description()) {
            <p class="text-muted-foreground text-sm">{{ description() }}</p>
          }
        </div>
        <div class="shrink-0"><ng-content /></div>
      </div>
      <ng-content select="[body]" />
    </div>
  `,
})
export class SettingCard {
  readonly icon = input.required<string>();
  readonly title = input.required<string>();
  readonly description = input('');
  /** Highlights the card (setting on). */
  readonly active = input(false);
  /** Dims the card (setting not available now). */
  readonly muted = input(false);
  /** Id of the title, for `labelledBy` on the control. */
  readonly titleId = `setting-${nextId++}`;
}
