import { NgTemplateOutlet } from '@angular/common';
import { booleanAttribute, ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

/** One row of a ranked list. `display` is the formatted value; `value` sets the bar. */
export interface BarRow {
  key: string;
  label: string;
  sub?: string | null;
  value: number;
  display: string;
  tip?: string;
  /** Opens a page (drill-down). */
  link?: string | unknown[] | null;
  /** Needs attention: warm bar. */
  warn?: boolean;
  /** Picked as the current filter: lit, the others pale. */
  active?: boolean;
}

/**
 * Ranked rows with a slim share bar along each row's bottom edge (dashboard-design: horizontal length for quantity,
 * 3 px rounded track). The longest bar is the largest value; negative values draw no bar.
 * A row with `link` opens a page; with `selectable`, a click emits `picked` (used as a filter).
 */
@Component({
  selector: 'app-bar-list',
  imports: [NgTemplateOutlet, RouterLink, HlmTooltipImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <ol class="flex flex-col gap-1" [attr.aria-label]="label()">
      @for (r of shown(); track r.key) {
        <li>
          @if (r.link) {
            <a class="hover:bg-muted/60 focus-visible:ring-ring/50 block rounded-md px-2 py-1.5 outline-none focus-visible:ring-[3px]"
              [routerLink]="r.link" [hlmTooltip]="r.tip ?? ''" [tooltipDisabled]="!r.tip">
              <ng-container *ngTemplateOutlet="body; context: { $implicit: r }" />
            </a>
          } @else if (selectable()) {
            <button type="button" class="hover:bg-muted/60 focus-visible:ring-ring/50 block w-full rounded-md px-2 py-1.5 text-start outline-none focus-visible:ring-[3px]"
              [class.bg-primary/5]="r.active" [attr.aria-pressed]="!!r.active" [hlmTooltip]="r.tip ?? ''" [tooltipDisabled]="!r.tip" (click)="picked.emit(r.key)">
              <ng-container *ngTemplateOutlet="body; context: { $implicit: r }" />
            </button>
          } @else {
            <div class="px-2 py-1.5" [hlmTooltip]="r.tip ?? ''" [tooltipDisabled]="!r.tip" [attr.tabindex]="r.tip ? 0 : null">
              <ng-container *ngTemplateOutlet="body; context: { $implicit: r }" />
            </div>
          }
        </li>
      }
    </ol>
    <ng-template #body let-r>
      <div class="flex items-baseline justify-between gap-3 text-sm">
        <span class="min-w-0 truncate">
          <span class="font-medium">{{ r.label }}</span>
          @if (r.sub) {
            <span class="text-muted-foreground text-xs"> · {{ r.sub }}</span>
          }
        </span>
        <span class="shrink-0 tabular-nums" [class.text-warning-text]="r.warn">{{ r.display }}</span>
      </div>
      <div class="bg-muted mt-1.5 h-[3px] overflow-hidden rounded-full" aria-hidden="true">
        <div class="h-full rounded-full transition-[width] duration-300 motion-reduce:transition-none"
          [class]="r.warn ? 'bg-warning' : anyActive() && !r.active ? 'bg-chart-1/30' : 'bg-chart-1'" [style.width.%]="pct(r)"></div>
      </div>
    </ng-template>
  `,
})
export class BarList {
  readonly rows = input.required<BarRow[]>();
  readonly label = input('');
  readonly selectable = input(false, { transform: booleanAttribute });
  /** Rows shown; the rest are summed by the caller if needed. */
  readonly limit = input(8);
  readonly picked = output<string>();

  protected readonly shown = computed(() => this.rows().slice(0, this.limit()));
  private readonly max = computed(() => Math.max(0, ...this.rows().map((r) => r.value)));
  protected readonly anyActive = computed(() => this.rows().some((r) => r.active));

  protected pct(r: BarRow): number {
    return this.max() > 0 && r.value > 0 ? Math.max(2, (r.value / this.max()) * 100) : 0;
  }
}
