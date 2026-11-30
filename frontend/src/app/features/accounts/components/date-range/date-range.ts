import { ChangeDetectionStrategy, Component, model } from '@angular/core';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { fiscalYearStart, monthStart, previousMonth, today } from '../../util/accounts.util';

export interface DateSpan {
  from: string;
  to: string;
}

export const thisMonth = (): DateSpan => ({ from: monthStart(today()), to: today() });

/** From / to with the presets accountants use. An impossible range is never emitted. */
@Component({
  selector: 'app-date-range',
  imports: [HlmButtonImports, HlmInputImports, HlmLabelImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-wrap items-end gap-2">
      <div class="flex flex-col gap-1">
        <label hlmLabel for="range-from" class="text-xs">From</label>
        <input hlmInput id="range-from" type="date" class="w-40" [value]="span().from" [max]="span().to" (change)="set($any($event.target).value, span().to)" />
      </div>
      <div class="flex flex-col gap-1">
        <label hlmLabel for="range-to" class="text-xs">To</label>
        <input hlmInput id="range-to" type="date" class="w-40" [value]="span().to" [min]="span().from" (change)="set(span().from, $any($event.target).value)" />
      </div>
      <button hlmBtn variant="outline" size="sm" type="button" (click)="month()">This month</button>
      <button hlmBtn variant="outline" size="sm" type="button" (click)="last()">Last month</button>
      <button hlmBtn variant="outline" size="sm" type="button" (click)="year()">This year</button>
    </div>
  `,
})
export class DateRange {
  readonly span = model.required<DateSpan>();

  protected set(from: string, to: string): void {
    if (from && to && from <= to) this.span.set({ from, to });
  }

  protected month(): void {
    this.span.set(thisMonth());
  }

  protected last(): void {
    this.span.set(previousMonth(today()));
  }

  protected year(): void {
    this.span.set({ from: fiscalYearStart(today()), to: today() });
  }
}
