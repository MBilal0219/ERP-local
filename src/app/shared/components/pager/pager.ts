import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronLeft, lucideChevronRight } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

/** Server-side paging controls for lists that can grow large (audit logs, tenants). */
@Component({
  selector: 'app-pager',
  imports: [NgIcon, HlmButtonImports],
  providers: [provideIcons({ lucideChevronLeft, lucideChevronRight })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="text-muted-foreground flex items-center justify-between gap-3 text-sm">
      <span class="tabular-nums">{{ total() }} {{ total() === 1 ? 'entry' : 'entries' }}</span>
      <div class="flex items-center gap-2">
        <button hlmBtn variant="outline" size="sm" type="button" [disabled]="page() <= 1" (click)="pageChange.emit(page() - 1)">
          <ng-icon name="lucideChevronLeft" class="rtl:rotate-180" /> Previous
        </button>
        <span class="tabular-nums">Page {{ page() }} of {{ pages() }}</span>
        <button hlmBtn variant="outline" size="sm" type="button" [disabled]="page() >= pages()" (click)="pageChange.emit(page() + 1)">
          Next <ng-icon name="lucideChevronRight" class="rtl:rotate-180" />
        </button>
      </div>
    </div>
  `,
})
export class Pager {
  readonly page = input.required<number>();
  readonly pageSize = input.required<number>();
  readonly total = input.required<number>();
  readonly pageChange = output<number>();

  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));
}
