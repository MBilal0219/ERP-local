import { ChangeDetectionStrategy, Component, DestroyRef, effect, inject, input, signal } from '@angular/core';

const VISIBLE_MS = 3_000;

/**
 * Subtle "Updated" marker shown for a few seconds after a live refresh (ERP module 01 §3), so data that changed
 * because of someone else is noticed without the page jumping. `at` = time of the last live refresh (0 = never).
 */
@Component({
  selector: 'app-live-pulse',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './live-pulse.html',
})
export class LivePulse {
  readonly at = input(0);

  protected readonly visible = signal(false);
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.clear());
    effect(() => {
      if (!this.at()) return;
      this.clear();
      this.visible.set(true);
      this.timer = setTimeout(() => this.visible.set(false), VISIBLE_MS);
    });
  }

  private clear(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
  }
}
