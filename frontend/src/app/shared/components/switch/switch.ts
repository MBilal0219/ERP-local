import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';

/** An on/off switch (role="switch"). Put a visible label next to it and point `labelledBy` or `ariaLabel` at it. */
@Component({
  selector: 'app-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button type="button" role="switch" [id]="inputId()" [attr.aria-checked]="checked()" [attr.aria-label]="ariaLabel()"
      [attr.aria-labelledby]="labelledBy()" [disabled]="disabled()" (click)="checked.set(!checked())"
      class="focus-visible:ring-ring/50 relative inline-flex h-6 w-11 shrink-0 cursor-pointer items-center rounded-full border-2 border-transparent transition-colors duration-200 ease-out outline-none focus-visible:ring-[3px] disabled:cursor-not-allowed disabled:opacity-50"
      [class]="checked() ? 'bg-primary' : 'bg-input'">
      <span class="bg-background pointer-events-none block size-5 rounded-full shadow-sm ring-0 transition-transform duration-200 ease-out"
        [class]="checked() ? 'translate-x-5 rtl:-translate-x-5' : 'translate-x-0'"></span>
    </button>
  `,
})
export class Switch {
  readonly checked = model(false);
  readonly disabled = input(false);
  readonly inputId = input<string | null>(null);
  readonly ariaLabel = input<string | null>(null);
  readonly labelledBy = input<string | null>(null);
}
