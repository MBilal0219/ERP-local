import { afterRenderEffect, ChangeDetectionStrategy, Component, computed, DestroyRef, Directive, effect, ElementRef, inject, input, signal } from '@angular/core';
import { Barcode } from '../../../../shared/components/barcode/barcode';
import { isSquare } from '../../../../shared/components/barcode/barcode-render';
import { fieldLabel, LabelData, LabelDesign, LabelElement } from '../../data-access/labels.api';
import { codeValue, DEMO_DATA, fieldText, monochrome } from './label-content';

/**
 * Shrinks a text's font (in 0.5 pt steps, down to 4 pt) until it fits its box. Measures again when the box gets its
 * size (a dialog opening, a tab shown), never while it has none.
 */
@Directive({ selector: '[appFitText]' })
export class FitText {
  private readonly el = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  readonly pt = input.required<number>({ alias: 'appFitText' });
  readonly enabled = input(true, { alias: 'fitEnabled' });
  readonly text = input<string>('', { alias: 'fitContent' });

  constructor() {
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(() => this.fit());
    observer?.observe(this.el.parentElement ?? this.el);
    inject(DestroyRef).onDestroy(() => observer?.disconnect());
    afterRenderEffect(() => {
      this.pt();
      this.text();
      this.enabled();
      this.fit();
    });
  }

  private fit(): void {
    const el = this.el;
    let size = this.pt();
    el.style.fontSize = `${size}pt`;
    if (!this.enabled() || el.clientWidth === 0 || el.clientHeight === 0) return;
    // One line: only its width counts. Several: the height, allowing for glyphs that reach a little past their line.
    const singleLine = getComputedStyle(el).whiteSpace === 'nowrap';
    const overflows = () =>
      el.scrollWidth > el.clientWidth + 0.5 || (!singleLine && el.scrollHeight > el.clientHeight + size * (96 / 72) * 0.3);
    while (size > 4 && overflows()) {
      size -= 0.5;
      el.style.fontSize = `${size}pt`;
    }
  }
}

const JUSTIFY = { Start: 'flex-start', Center: 'center', End: 'flex-end' } as const;
const TEXT_ALIGN = { Start: 'start', Center: 'center', End: 'end' } as const;

/**
 * One label drawn at its real size in mm (module 06b): the designer's canvas and preview now, the print sheet in step 3.
 * Black on white whatever the theme, because that is what the printer prints. Scale it with CSS for the screen.
 */
@Component({
  selector: 'app-label-view',
  imports: [Barcode, FitText],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <div class="relative overflow-hidden bg-white text-black" [style.width.mm]="widthMm()" [style.height.mm]="heightMm()"
      style="font-family: Inter, ui-sans-serif, system-ui, sans-serif; line-height: 1.15">
      @for (el of design().elements; track el.id) {
        <div class="absolute" [style.left.mm]="el.x" [style.top.mm]="el.y" [style.width.mm]="el.w" [style.height.mm]="el.h">
          @switch (el.kind) {
            @case ('Code') {
              <div class="flex size-full items-center justify-center">
                <div [style.width.mm]="square(el) ? side(el) : el.w" [style.height.mm]="square(el) ? side(el) : el.h">
                  <app-barcode size="fill" [value]="value(el)" [symbology]="el.symbology ?? 'Code128'" [showText]="el.showText !== false"
                    [textPt]="barTextPt(el)" [logo]="el.logo ? shownLogo() : null" [logoPercent]="logoPercent()"
                    [dpi]="dpi()" [widthMm]="square(el) ? null : el.w" />
                </div>
              </div>
            }
            @case ('Logo') {
              @if (shownLogo(); as src) {
                <img [src]="src" alt="" class="size-full object-contain" />
              } @else if (placeholders()) {
                <div class="flex size-full items-center justify-center border border-dashed border-neutral-400 text-[7pt] text-neutral-500">Logo</div>
              }
            }
            @case ('Line') {
              <div class="absolute bg-black" [style.left.mm]="0" [style.top.mm]="0"
                [style.width.mm]="el.w >= el.h ? el.w : (el.strokeMm ?? 0.3)" [style.height.mm]="el.w >= el.h ? (el.strokeMm ?? 0.3) : el.h"></div>
            }
            @case ('Box') {
              <div class="size-full border-solid border-black" [style.border-width.mm]="el.strokeMm ?? 0.3"></div>
            }
            @default {
              <div class="flex size-full" [style.align-items]="(el.maxLines ?? 1) > 1 ? 'flex-start' : 'center'"
                [style.justify-content]="justify(el)">
                <div class="max-h-full w-full overflow-hidden" [appFitText]="el.fontPt ?? 8" [fitEnabled]="el.shrink !== false" [fitContent]="text(el)"
                  [style.font-weight]="el.bold ? 700 : 400" [style.text-align]="textAlign(el)"
                  [style.white-space]="(el.maxLines ?? 1) > 1 ? 'normal' : 'nowrap'" [style.max-height.pt]="maxHeight(el)"
                  [class.text-neutral-400]="isPlaceholder(el)" [attr.lang]="urdu(el) ? 'ur' : null" [attr.dir]="urdu(el) ? 'rtl' : null">{{ text(el) }}</div>
              </div>
            }
          }
        </div>
      }
    </div>
  `,
})
export class LabelView {
  readonly widthMm = input.required<number>();
  readonly heightMm = input.required<number>();
  readonly design = input.required<LabelDesign>();
  /** The item's values; null = sample values. */
  readonly data = input<LabelData | null>(null);
  readonly logo = input<string | null>(null);
  readonly logoPercent = input(16);
  /** Printing: the printer's dots per inch, so barcode bars are whole dots (null on screen). */
  readonly dpi = input<number | null>(null);
  /** Designer: empty fields show their name and the logo spot shows when there is no logo. */
  readonly placeholders = input(false);

  private readonly values = computed(() => this.data() ?? DEMO_DATA);
  private readonly monoLogo = signal<string | null>(null);
  /** On a black-only printer the logo prints black and white, so the preview shows that. */
  protected readonly shownLogo = computed(() => (this.design().thermal ? this.monoLogo() : this.logo()));

  constructor() {
    effect((onCleanup) => {
      const logo = this.logo();
      const thermal = this.design().thermal;
      let current = true;
      onCleanup(() => (current = false));
      if (!logo || !thermal) return this.monoLogo.set(null);
      void monochrome(logo).then((mono) => current && this.monoLogo.set(mono));
    });
  }

  protected square(el: LabelElement): boolean {
    return isSquare(el.symbology ?? 'Code128');
  }

  protected side(el: LabelElement): number {
    return Math.min(el.w, el.h);
  }

  protected value(el: LabelElement): string {
    return codeValue(el, this.values());
  }

  protected barTextPt(el: LabelElement): number {
    return Math.max(4, Math.min(el.fontPt ?? 7, el.h * 0.8));
  }

  protected text(el: LabelElement): string {
    return fieldText(el, this.values(), this.placeholders(), fieldLabel(el.field));
  }

  protected isPlaceholder(el: LabelElement): boolean {
    return el.kind === 'Field' && !this.values().fields[el.field ?? ''];
  }

  protected urdu(el: LabelElement): boolean {
    return el.kind === 'Field' && el.field === 'nameUr';
  }

  protected justify(el: LabelElement): string {
    return JUSTIFY[el.align ?? 'Start'];
  }

  protected textAlign(el: LabelElement): string {
    return TEXT_ALIGN[el.align ?? 'Start'];
  }

  /** Lines × line height, so a text never shows more lines than it may. */
  protected maxHeight(el: LabelElement): number | null {
    const lines = el.maxLines ?? 1;
    return lines > 1 ? lines * (el.fontPt ?? 8) * 1.15 : null;
  }
}

/** CSS pixels in one millimetre (96 dpi). */
export const PX_PER_MM = 96 / 25.4;

/** A label scaled down to fit a box, for lists and pickers. */
@Component({
  selector: 'app-label-thumb',
  imports: [LabelView],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex items-center justify-center overflow-hidden' },
  template: `
    <div class="overflow-hidden shadow-sm ring-1 ring-black/10" [style.width.px]="widthMm() * PX_PER_MM * scale()" [style.height.px]="heightMm() * PX_PER_MM * scale()">
      <app-label-view class="origin-top-left" [style.transform]="'scale(' + scale() + ')'" [widthMm]="widthMm()" [heightMm]="heightMm()"
        [design]="design()" [data]="data()" [logo]="logo()" [logoPercent]="logoPercent()" />
    </div>
  `,
})
export class LabelThumb {
  protected readonly PX_PER_MM = PX_PER_MM;
  readonly widthMm = input.required<number>();
  readonly heightMm = input.required<number>();
  readonly design = input.required<LabelDesign>();
  readonly data = input<LabelData | null>(null);
  readonly logo = input<string | null>(null);
  readonly logoPercent = input(16);
  /** The box it must fit, in CSS pixels. */
  readonly boxWidth = input(220);
  readonly boxHeight = input(120);

  protected readonly scale = computed(() =>
    Math.min(this.boxWidth() / (this.widthMm() * PX_PER_MM), this.boxHeight() / (this.heightMm() * PX_PER_MM), 3),
  );
}
