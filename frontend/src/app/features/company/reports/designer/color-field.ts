import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmInputImports } from '@spartan-ng/helm/input';

/** A colour in the designer: the picker, and the hex code to type. `merge` is true while the picker is being dragged. */
@Component({
  selector: 'app-color-field',
  imports: [HlmInputImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex items-center gap-1.5' },
  template: `
    <input type="color" class="border-input size-8 shrink-0 cursor-pointer rounded-md border bg-transparent p-0.5" [value]="value() ?? '#FFFFFF'"
      [attr.aria-label]="label() + ' picker'" (input)="changed.emit({ value: $any($event.target).value.toUpperCase(), merge: true })" />
    <input hlmInput class="h-8 min-w-0 font-mono text-xs uppercase" maxlength="7" spellcheck="false" autocomplete="off" [attr.id]="inputId()" [value]="value() ?? ''"
      [attr.aria-label]="label()" (change)="typed($event)" />
  `,
})
export class ColorField {
  readonly value = input<string | null>(null);
  readonly label = input('Colour');
  readonly inputId = input<string | null>(null);
  readonly changed = output<{ value: string; merge: boolean }>();

  protected typed(event: Event): void {
    const box = event.target as HTMLInputElement;
    let v = box.value.trim();
    if (/^[0-9a-f]{6}$/i.test(v)) v = '#' + v;
    if (/^#[0-9a-f]{6}$/i.test(v)) {
      this.changed.emit({ value: v.toUpperCase(), merge: false });
      return;
    }
    toast.error('A colour is a hex code like #0F4C4C');
    box.value = this.value() ?? '';
  }
}
