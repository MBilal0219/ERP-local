import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon } from '@ng-icons/core';

let nextId = 0;

/**
 * One setting as a card: icon, title and what it does on the left, its control (switch, number…) on the right.
 * Extra content (inputs that belong to the setting) goes in the `[body]` slot under the description.
 */
@Component({
  selector: 'app-setting-card',
  imports: [NgIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <div class="bg-card flex h-full items-start gap-3 rounded-xl border p-4 transition-colors" [class.opacity-60]="muted()" [class.border-primary]="active()">
      <span class="bg-primary/10 text-primary flex size-9 shrink-0 items-center justify-center rounded-lg" aria-hidden="true">
        <ng-icon [name]="icon()" size="18" />
      </span>
      <div class="flex min-w-0 flex-1 flex-col gap-1">
        <h3 class="text-sm leading-tight font-semibold" [id]="titleId">{{ title() }}</h3>
        <p class="text-muted-foreground text-sm">{{ description() }}</p>
        <ng-content select="[body]" />
      </div>
      <div class="shrink-0 pt-0.5"><ng-content /></div>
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
