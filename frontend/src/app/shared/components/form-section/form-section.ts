import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';

/** Column count of the section's field grid (one column on phones). */
export type FormSectionCols = 1 | 2 | 3 | 4;

const COLS: Record<FormSectionCols, string> = {
  1: 'grid gap-x-4 gap-y-3',
  2: 'grid gap-x-4 gap-y-3 md:grid-cols-2',
  3: 'grid gap-x-4 gap-y-3 md:grid-cols-3',
  4: 'grid gap-x-4 gap-y-3 md:grid-cols-4',
};

/**
 * One block of a form, on spartan's card: title, optional description, an optional badge/button on the right
 * (`<x sectionAction>`), optional controls under the description (`<x sectionHeader>`), then the fields in a grid. The field spacing lives here only, so every form has the same
 * compact density; the card's own padding comes from `provideHlmCardConfig` in app.config.
 *
 *   <app-form-section title="Contact" [cols]="2">
 *     <div hlmField>…</div>
 *   </app-form-section>
 */
@Component({
  selector: 'app-form-section',
  imports: [HlmCardImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard>
      <div hlmCardHeader class="border-b">
        <!-- Not hlmCardTitle: the compact cards (size sm) shrink it to the label size, and a section heading must lead. -->
        <h2 class="text-base leading-snug font-semibold">{{ title() }}</h2>
        @if (description(); as text) {
          <p hlmCardDescription>{{ text }}</p>
        }
        <div hlmCardAction><ng-content select="[sectionAction]" /></div>
        <ng-content select="[sectionHeader]" />
      </div>
      <div hlmCardContent [class]="gridClass()">
        <ng-content />
      </div>
    </section>
  `,
})
export class FormSection {
  readonly title = input.required<string>();
  readonly description = input<string | null>(null);
  readonly cols = input<FormSectionCols>(2);

  protected readonly gridClass = computed(() => COLS[this.cols()]);
}
