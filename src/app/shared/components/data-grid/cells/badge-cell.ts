import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { ICellRendererAngularComp } from 'ag-grid-angular';
import { ICellRendererParams } from 'ag-grid-community';
import { StatusBadge, StatusVariant } from '../../status-badge/status-badge';

export interface BadgeCellValue {
  text: string;
  variant: StatusVariant;
}

/** Cell renderer: expects a `valueGetter`/`field` returning BadgeCellValue (or an array of them). */
@Component({
  selector: 'app-badge-cell',
  imports: [StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex h-full flex-wrap items-center gap-1">
      @for (badge of badges(); track $index) {
        <app-status-badge [text]="badge.text" [variant]="badge.variant" />
      }
    </div>
  `,
})
export class BadgeCell implements ICellRendererAngularComp {
  protected readonly badges = signal<BadgeCellValue[]>([]);

  agInit(params: ICellRendererParams): void {
    this.set(params.value);
  }

  refresh(params: ICellRendererParams): boolean {
    this.set(params.value);
    return true;
  }

  private set(value: BadgeCellValue | BadgeCellValue[] | null | undefined): void {
    this.badges.set(value ? (Array.isArray(value) ? value : [value]) : []);
  }
}
