import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { monthLong, monthShort } from '../../util/dashboard.util';

export interface MonthSeries {
  label: string;
  /** Lit bar (the period's month) and pale bar (earlier months) classes. */
  lit: string;
  pale: string;
}

/**
 * Months as grouped bars (one bar per series), the last month lit and the earlier ones pale (dashboard-design:
 * the lit bar among pale bars). Each month is one tooltip stop with every series' value.
 */
@Component({
  selector: 'app-month-bars',
  imports: [HlmTooltipImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-2' },
  template: `
    @if (series().length > 1) {
      <div class="text-muted-foreground flex flex-wrap gap-3 text-xs">
        @for (s of series(); track s.label) {
          <span class="flex items-center gap-1.5"><span class="size-2 rounded-full" [class]="s.lit"></span>{{ s.label }}</span>
        }
      </div>
    }
    <ol class="flex min-h-32 flex-1 items-end gap-2" [attr.aria-label]="label()">
      @for (m of bars(); track m.month; let last = $last) {
        <li class="flex h-full flex-1 flex-col items-center justify-end gap-1.5" [hlmTooltip]="m.tip" [attr.aria-label]="m.tip" tabindex="0">
          <div class="flex w-full flex-1 items-end gap-0.5">
            @for (v of m.values; track $index) {
              <div class="bg-muted relative h-full flex-1 overflow-hidden rounded-md">
                <div class="absolute inset-x-0 bottom-0 rounded-md transition-[height] duration-300 motion-reduce:transition-none"
                  [class]="last ? series()[$index].lit : series()[$index].pale" [style.height.%]="v"></div>
              </div>
            }
          </div>
          <span class="text-xs" [class]="last ? 'font-medium' : 'text-muted-foreground'">{{ m.short }}</span>
        </li>
      }
    </ol>
  `,
})
export class MonthBars {
  readonly months = input.required<{ month: string; values: number[] }[]>();
  readonly series = input.required<MonthSeries[]>();
  readonly format = input.required<(v: number) => string>();
  readonly label = input('');
  /** The last month is not over yet: its tooltip says "so far". */
  readonly running = input(false);

  protected readonly bars = computed(() => {
    const list = this.months();
    const max = Math.max(1, ...list.flatMap((m) => m.values));
    const fmt = this.format();
    return list.map((m, i) => ({
      month: m.month,
      short: monthShort(m.month),
      values: m.values.map((v) => (v > 0 ? Math.max(2, (v / max) * 100) : 0)),
      tip: `${monthLong(m.month)}${this.running() && i === list.length - 1 ? ' (so far)' : ''} · `
        + m.values.map((v, j) => `${this.series()[j]?.label ?? ''} ${fmt(v)}`).join(' · '),
    }));
  });
}
