import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

const WIDTHS = ['w-3/4', 'w-1/2', 'w-2/3', 'w-5/6', 'w-2/5'];

/**
 * Loading state for every list (M00 §8): a real table — the list's own column headers with skeleton cells —
 * so the page keeps its shape while data is fetched. Used by DataGrid and by plain spartan tables.
 */
@Component({
  selector: 'app-table-skeleton',
  imports: [NgScrollbar, HlmScrollAreaImports, HlmSkeletonImports, HlmTableImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './table-skeleton.html',
})
export class TableSkeleton {
  readonly headers = input.required<string[]>();
  readonly rows = input(6);
  /** Off when the table already sits inside a card. */
  readonly bordered = input(true);
  /** Headers whose column is right-aligned when loaded (amounts, quantities), so nothing shifts when data comes. */
  readonly end = input<string[]>([]);

  protected readonly rowList = computed(() => Array.from({ length: this.rows() }, (_, i) => i));

  protected width(row: number, column: number): string {
    return `h-4 ${WIDTHS[(row + column * 2) % WIDTHS.length]}`;
  }
}
