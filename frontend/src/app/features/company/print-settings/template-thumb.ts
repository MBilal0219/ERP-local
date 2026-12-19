import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { isThermal, PageFormat } from './template-designer/canvas.model';

/** A tiny page in a ready design's shape (invoice, voucher, letterhead, empty) and the page's proportions, to tell templates apart. */
@Component({
  selector: 'app-template-thumb',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex h-20 items-center justify-center', 'aria-hidden': 'true' },
  template: `
    <div class="flex h-full flex-col gap-1 overflow-hidden rounded-sm border bg-white p-1.5 shadow-xs" [class.w-9]="roll()" [class.aspect-[210/297]]="!roll()">
      @switch (starter()) {
        @case ('Blank') {
          <div class="flex-1 rounded-[2px] border border-dashed border-neutral-300"></div>
        }
        @case ('Letterhead') {
          <div class="flex items-center gap-1 border-b-2 border-[#0F4C4C] pb-0.5">
            <span class="size-2 rounded-[1px] bg-neutral-300"></span><span class="h-1 flex-1 rounded-full bg-[#0F4C4C]"></span>
          </div>
          <div class="flex-1"></div>
          <div class="h-0.5 rounded-full bg-neutral-200"></div>
        }
        @default {
          <div class="flex items-center gap-1 border-b border-[#0F4C4C] pb-0.5">
            <span class="size-2 rounded-[1px] bg-neutral-300"></span><span class="h-1 flex-1 rounded-full bg-[#0F4C4C]"></span>
          </div>
          <div class="flex gap-1"><span class="h-1 w-1/2 rounded-full bg-neutral-300"></span><span class="h-1 w-1/3 rounded-full bg-neutral-200"></span></div>
          <div class="h-1 rounded-[1px] bg-[#0F4C4C]"></div>
          @for (r of rows(); track r) {
            <div class="h-0.5 rounded-full bg-neutral-200"></div>
          }
          <div class="ms-auto h-1 w-1/3 rounded-full bg-neutral-400"></div>
        }
      }
    </div>
  `,
})
export class TemplateThumb {
  readonly starter = input.required<string>();
  readonly format = input<PageFormat>('A4');
  protected readonly roll = computed(() => isThermal(this.format()));
  protected readonly rows = computed(() => (this.starter() === 'Voucher' ? [1, 2] : [1, 2, 3]));
}
