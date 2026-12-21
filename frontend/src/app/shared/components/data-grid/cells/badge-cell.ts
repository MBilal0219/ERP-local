import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { StatusBadge, StatusVariant } from '../../status-badge/status-badge';
import { CellParams } from '../grid-column';

export interface BadgeCellValue {
  text: string;
  variant: StatusVariant;
}

/** Cell component: expects a `valueGetter`/`field` returning BadgeCellValue (or an array of them). */
@Component({
  selector: 'app-badge-cell',
  imports: [StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-wrap items-center gap-1">
      @for (badge of badges(); track $index) {
        <app-status-badge [text]="badge.text" [variant]="badge.variant" />
      }
    </div>
  `,
})
export class BadgeCell {
  readonly params = input.required<CellParams<unknown, BadgeCellValue | BadgeCellValue[] | null | undefined>>();
  protected readonly badges = computed(() => {
    const value = this.params().value;
    return value ? (Array.isArray(value) ? value : [value]) : [];
  });
}
