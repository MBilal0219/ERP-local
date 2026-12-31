import { booleanAttribute, ChangeDetectionStrategy, Component, Directive, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBanknote, lucideBuilding2, lucideCalendar, lucideCalendarClock, lucideFileText, lucideHash, lucideLandmark, lucidePhone,
  lucideTag, lucideTruck, lucideUser, lucideWarehouse,
} from '@ng-icons/lucide';

/** The icons a fact may name (kept small on purpose: one look for the same kind of fact everywhere). */
const FACT_ICONS = {
  lucideBanknote, lucideBuilding2, lucideCalendar, lucideCalendarClock, lucideFileText, lucideHash, lucideLandmark, lucidePhone,
  lucideTag, lucideTruck, lucideUser, lucideWarehouse,
};
export type FactIcon = keyof typeof FACT_ICONS;

/**
 * The shared pieces of a document's detail page: a facts grid and a totals list.
 * `<dl appFacts><div appFact label="Date">{{ d | appDate }}</div>…</dl>` and
 * `<dl appTotals><div appTotal label="Subtotal">…</div><div appTotal label="Total" strong>…</div></dl>`.
 * A page shows only the facts it has: wrap optional ones in @if, never print an empty one.
 */
@Directive({
  selector: 'dl[appFacts]',
  host: { class: 'grid grid-cols-1 gap-x-6 gap-y-4 min-[480px]:grid-cols-2 md:grid-cols-3 xl:grid-cols-6' },
})
export class DocFacts {}

@Component({
  selector: 'div[appFact]',
  imports: [NgIcon],
  providers: [provideIcons(FACT_ICONS)],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'grid min-w-0 items-start gap-x-2.5 gap-y-0.5',
    '[style.grid-template-columns]': "icon() ? 'auto minmax(0, 1fr)' : null",
  },
  template: `
    @if (icon(); as name) {
      <span class="bg-muted text-muted-foreground row-span-2 mt-0.5 flex size-8 items-center justify-center rounded-md" aria-hidden="true">
        <ng-icon [name]="name" class="text-sm" />
      </span>
    }
    <dt class="text-muted-foreground text-xs">{{ label() }}</dt>
    <dd class="text-sm font-medium break-words"><ng-content /></dd>
  `,
})
export class DocFact {
  readonly label = input.required<string>();
  readonly icon = input<FactIcon | null>(null);
}

@Directive({
  selector: 'dl[appTotals]',
  host: { class: 'flex flex-col gap-2 text-sm tabular-nums' },
})
export class DocTotals {}

/** One line of the totals; `strong` for a total, `rule` to draw a line above it (a new group). */
@Component({
  selector: 'div[appTotal]',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'flex items-baseline justify-between gap-4',
    '[class.border-t]': 'rule()',
    '[class.pt-2]': 'rule()',
  },
  template: `
    <dt [class]="strong() ? 'font-medium' : 'text-muted-foreground'">{{ label() }}</dt>
    <dd class="bidi-ltr text-end" [class.font-semibold]="strong()"><ng-content /></dd>
  `,
})
export class DocTotal {
  readonly label = input.required<string>();
  readonly strong = input(false, { transform: booleanAttribute });
  readonly rule = input(false, { transform: booleanAttribute });
}

export const DocImports = [DocFacts, DocFact, DocTotals, DocTotal] as const;
