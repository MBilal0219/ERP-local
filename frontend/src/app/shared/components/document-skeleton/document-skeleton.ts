import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { TableSkeleton } from '../table-skeleton/table-skeleton';

/**
 * Loading state of a document page (sale, purchase, voucher, order…) in the page's own shape: the header with its
 * buttons, the summary card and the lines table with its real column names, skeleton only where the data goes.
 */
@Component({
  selector: 'app-document-skeleton',
  imports: [HlmCardImports, HlmSkeletonImports, TableSkeleton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  template: `
    <div class="flex flex-wrap items-start justify-between gap-3" role="status" aria-busy="true" aria-label="Loading">
      <div class="flex flex-col gap-2">
        <!-- on the page background: a shade darker than the card skeletons, or it vanishes -->
        <div hlmSkeleton class="bg-foreground/10 h-8 w-56"></div>
        <div hlmSkeleton class="bg-foreground/10 h-4 w-40"></div>
      </div>
      <div class="flex gap-2">
        @for (b of buttonList; track b) {
          <div hlmSkeleton class="bg-foreground/10 h-9 w-20 rounded-md"></div>
        }
      </div>
    </div>
    <section hlmCard>
      <div hlmCardHeader class="gap-2">
        <div class="flex items-center gap-2">
          <div hlmSkeleton class="h-6 w-32"></div>
          <div hlmSkeleton class="h-5 w-16 rounded-full"></div>
        </div>
        <div hlmSkeleton class="h-4 w-3/4 max-w-xl"></div>
        <div hlmSkeleton class="h-4 w-48"></div>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <app-table-skeleton [headers]="headers()" [end]="end()" [rows]="rows()" [bordered]="false" />
        <div class="ms-auto flex w-full max-w-xs flex-col gap-2">
          @for (t of totalList; track t) {
            <div class="flex justify-between"><div hlmSkeleton class="h-4 w-24"></div><div hlmSkeleton class="h-4 w-28"></div></div>
          }
        </div>
      </div>
    </section>
  `,
})
export class DocumentSkeleton {
  /** The lines table's column names, as the loaded page shows them. */
  readonly headers = input.required<string[]>();
  /** Of those, the right-aligned ones (amounts, quantities). */
  readonly end = input<string[]>([]);
  readonly rows = input(4);
  protected readonly buttonList = [0, 1, 2];
  protected readonly totalList = [0, 1, 2];
}
