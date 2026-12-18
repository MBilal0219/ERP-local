import { Directive } from '@angular/core';
import { BrnSwitchThumb } from '@spartan-ng/brain/switch';
import { classes } from '@spartan-ng/helm/utils';

@Directive({
  selector: '[hlmSwitchThumb],hlm-switch-thumb',
  hostDirectives: [BrnSwitchThumb],
  host: { 'data-slot': 'switch-thumb' },
})
export class HlmSwitchThumb {
  constructor() {
    classes(
      () =>
        'bg-background dark:data-unchecked:bg-foreground dark:data-checked:bg-primary-foreground rounded-full group-data-[size=default]/switch:size-3.5 group-data-[size=sm]/switch:size-2.5 data-unchecked:translate-x-0 group-data-[size=default]/switch:data-checked:ltr:translate-x-[calc(1.125rem-2px)] group-data-[size=default]/switch:data-checked:rtl:-translate-x-[calc(1.125rem-2px)] group-data-[size=sm]/switch:data-checked:ltr:translate-x-[calc(0.875rem-2px)] group-data-[size=sm]/switch:data-checked:rtl:-translate-x-[calc(0.875rem-2px)] shadow-sm pointer-events-none block ring-0 transition-transform',
    );
  }
}
