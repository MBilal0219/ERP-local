import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NgIcon } from '@ng-icons/core';

/**
 * A gradient page banner in the theme's primary colour: eyebrow, title and one line of context on the left, the page
 * actions on the right (as the eas-accounts setup screens open). Put the buttons in the default
 * slot: `border-white/30 bg-white/15 text-white` for secondary ones, `bg-white text-primary` for the main one.
 */
@Component({
  selector: 'app-page-hero',
  imports: [NgIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <header
      class="text-primary-foreground shadow-primary flex flex-col gap-4 rounded-2xl bg-linear-to-br from-[color-mix(in_oklab,var(--primary)_45%,black)] via-[color-mix(in_oklab,var(--primary)_80%,black)] to-primary px-6 py-6 md:flex-row md:items-center md:justify-between md:px-7">
      <div class="flex min-w-0 flex-col gap-1.5">
        <span class="inline-flex items-center gap-1.5 text-xs font-bold tracking-widest uppercase opacity-85">
          @if (icon()) {
            <ng-icon [name]="icon()!" size="14" aria-hidden="true" />
          }
          {{ eyebrow() }}
        </span>
        <h1 class="text-2xl font-semibold tracking-tight md:text-[1.75rem]">{{ title() }}</h1>
        @if (description()) {
          <p class="max-w-3xl text-sm text-white/80">{{ description() }}</p>
        }
      </div>
      <div class="flex flex-wrap items-center gap-2"><ng-content /></div>
    </header>
  `,
})
export class PageHero {
  readonly eyebrow = input('');
  readonly icon = input<string | null>(null);
  readonly title = input.required<string>();
  readonly description = input('');
}

