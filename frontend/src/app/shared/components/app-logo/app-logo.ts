import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * EAS ERP mark: a rounded tile with an "E" drawn as three ledger lines and a data point on the middle line
 * (books + numbers). Colours come only from theme tokens, so it follows light/dark and the RealTec palette.
 * `inverse` is for placing the mark on a `bg-primary` surface (tile and marks swap).
 * Keep in sync with public/favicon.svg and public/splash/loader.json.
 */
@Component({
  selector: 'app-logo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-flex shrink-0', '[style.width.px]': 'size()', '[style.height.px]': 'size()' },
  template: `
    <svg viewBox="0 0 32 32" class="size-full" aria-hidden="true">
      <rect width="32" height="32" rx="8" [class]="tile()" />
      <g [class]="mark()">
        <rect x="9" y="8" width="3.5" height="16" rx="1.25" />
        <rect x="9" y="8" width="14" height="3.5" rx="1.75" />
        <rect x="9" y="14.25" width="8.5" height="3.5" rx="1.75" />
        <rect x="9" y="20.5" width="14" height="3.5" rx="1.75" />
      </g>
      <circle cx="21.75" cy="16" r="2.1" [class]="dot()" />
    </svg>
  `,
})
export class AppLogo {
  readonly size = input(32);
  readonly inverse = input(false);

  protected readonly tile = computed(() => (this.inverse() ? 'fill-primary-foreground' : 'fill-primary'));
  protected readonly mark = computed(() => (this.inverse() ? 'fill-primary' : 'fill-primary-foreground'));
  protected readonly dot = computed(() => `${this.mark()} opacity-70`);
}
