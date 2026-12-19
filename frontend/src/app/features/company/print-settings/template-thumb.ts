import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { DesignPreset } from './print-settings.api';

/** A tiny page in a ready design's style, to tell templates apart at a glance. */
@Component({
  selector: 'app-template-thumb',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block', 'aria-hidden': 'true' },
  template: `
    <div class="flex h-16 flex-col gap-1.5 overflow-hidden rounded-sm border bg-white p-2">
      @switch (preset()) {
        @case ('Modern') {
          <div class="flex h-5 items-center justify-between rounded px-1.5" [style.background]="color()">
            <span class="h-1.5 w-10 rounded-full bg-white/90"></span><span class="size-3 rounded-sm bg-white/90"></span>
          </div>
        }
        @case ('Minimal') {
          <div class="flex flex-col items-center gap-1 border-b pb-1">
            <span class="h-1.5 w-12 rounded-full bg-neutral-700"></span><span class="h-1 w-16 rounded-full bg-neutral-300"></span>
          </div>
        }
        @case ('Blank') {
          <div class="h-5 rounded-sm border border-dashed border-neutral-300"></div>
        }
        @default {
          <div class="flex items-center gap-1.5 border-b-2 pb-1" [style.border-color]="color()">
            <span class="size-3.5 rounded-sm bg-neutral-300"></span>
            <span class="flex flex-col gap-1"><span class="h-1.5 w-12 rounded-full" [style.background]="color()"></span><span class="h-1 w-16 rounded-full bg-neutral-300"></span></span>
          </div>
        }
      }
      <div class="h-1.5 rounded-[2px]" [style.background]="preset() === 'Minimal' ? 'transparent' : color()"
        [style.border-bottom]="preset() === 'Minimal' ? '1.5px solid ' + color() : null"></div>
      <div class="h-1.5 rounded-[2px] bg-neutral-100"></div>
    </div>
  `,
})
export class TemplateThumb {
  readonly preset = input.required<DesignPreset>();
  readonly color = input.required<string>();
}
