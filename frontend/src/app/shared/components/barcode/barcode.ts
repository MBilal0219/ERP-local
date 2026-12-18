import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { drawCode, drawError, isSquare, logoSide } from './barcode-render';

export type BarcodeSize = 'xs' | 'sm' | 'md' | 'lg' | 'fill';

const LINEAR: Record<BarcodeSize, string> = { xs: 'h-8 w-24', sm: 'h-12 w-36', md: 'h-20 w-56', lg: 'h-28 w-80', fill: 'size-full' };
const SQUARE: Record<BarcodeSize, string> = { xs: 'size-8', sm: 'size-16', md: 'size-32', lg: 'size-48', fill: 'size-full' };

/**
 * One barcode or QR code, drawn in the browser (module 06b). A QR code can carry the company logo in its centre, on a
 * white pad covering at most 20% of the code; it is then drawn with error correction H so it still scans.
 * Always on white, so it reads in dark mode too.
 *
 * size="fill" is for labels: the code fills its box (bars stretch to it), and the digits under a barcode are drawn as
 * text in `textPt` points, the size a label prints at.
 *
 *   <app-barcode [value]="code" symbology="QrCode" [logo]="logoUrl" [logoPercent]="16" size="md" />
 */
@Component({
  selector: 'app-barcode',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class]': 'hostClass()' },
  template: `
    <div class="relative flex flex-col overflow-hidden bg-white" [class]="boxClass()" role="img" [attr.aria-label]="label()">
      @if (error(); as text) {
        <span class="text-destructive flex size-full items-center justify-center text-center text-[11px] leading-tight" [title]="text">Cannot draw</span>
      } @else if (svg(); as markup) {
        <div class="mx-auto min-h-0 flex-1" [class.w-full]="!snappedMm()" [style.width.mm]="snappedMm()" [innerHTML]="markup"></div>
        @if (textLine()) {
          <div class="w-full shrink-0 overflow-hidden text-center leading-none whitespace-nowrap text-black" [style.font-size.pt]="textPt()"
            style="font-family: ui-monospace, monospace; padding-top: 0.3mm">{{ value() }}</div>
        }
        @if (showLogo()) {
          <div class="absolute top-1/2 left-1/2 flex -translate-x-1/2 -translate-y-1/2 items-center justify-center bg-white"
            [style.padding.%]="logoWidth() / 10" [style.width.%]="logoWidth()" [style.height.%]="logoWidth()">
            <img [src]="logo()" alt="" class="max-h-full max-w-full object-contain" />
          </div>
        }
      }
    </div>
  `,
})
export class Barcode {
  private readonly sanitizer = inject(DomSanitizer);

  readonly value = input.required<string>();
  readonly symbology = input<string>('Code128');
  /** The company logo (data URL) for the centre of a QR code; ignored for other types. */
  readonly logo = input<string | null>(null);
  readonly logoPercent = input(16);
  readonly size = input<BarcodeSize>('sm');
  /** The digits under a barcode. */
  readonly showText = input(true);
  /** Size of those digits with size="fill". */
  readonly textPt = input(6);
  /**
   * Printing (size="fill"): the printer's dots per inch and the box width in mm. A barcode is then narrowed to a whole
   * number of printer dots per bar, so every bar prints the same width — what keeps cheap thermal printers readable.
   */
  readonly dpi = input<number | null>(null);
  readonly widthMm = input<number | null>(null);

  /** The drawn code's width in bwip units (3 per module at scale 3, padding included). */
  private readonly units = signal(0);
  protected readonly snappedMm = computed(() => snapToDots(this.units(), this.widthMm(), this.dpi(), this.fill() && !this.square()));

  protected readonly svg = signal<SafeHtml | null>(null);
  protected readonly error = signal<string | null>(null);
  private readonly fill = computed(() => this.size() === 'fill');
  private readonly square = computed(() => isSquare(this.symbology()));
  protected readonly showLogo = computed(() => this.symbology() === 'QrCode' && !!this.logo());
  /** With fill, a barcode's digits are HTML text in label points (bwip's own text would stretch with the bars). */
  protected readonly textLine = computed(() => this.fill() && !this.square() && this.showText());
  protected readonly logoWidth = computed(() => logoSide(this.logoPercent()) * 100);
  protected readonly hostClass = computed(() => (this.fill() ? 'block size-full' : 'inline-flex'));
  protected readonly boxClass = computed(() => `${(this.square() ? SQUARE : LINEAR)[this.size()]} ${this.fill() ? '' : 'rounded-sm p-1'}`);
  protected readonly label = computed(() => `${this.symbology() === 'QrCode' ? 'QR code' : 'Barcode'} ${this.value()}`);

  constructor() {
    effect((onCleanup) => {
      const value = this.value();
      const symbology = this.symbology();
      const withLogo = this.showLogo();
      const fill = this.fill();
      const text = fill ? false : this.showText();
      let current = true;
      onCleanup(() => (current = false));
      if (!value) {
        this.svg.set(null);
        return;
      }
      drawCode(value, symbology, withLogo, { text, stretch: fill }).then(
        // bwip-js output: paths and rects only, made from the code, never from user markup
        (drawn) => current && (this.error.set(null), this.units.set(drawn.width), this.svg.set(this.sanitizer.bypassSecurityTrustHtml(drawn.svg))),
        (e) => current && (this.svg.set(null), this.error.set(drawError(e))),
      );
    });
  }
}

/** bwip-js draws 3 units per module at scale 3. */
const UNITS_PER_MODULE = 3;

/**
 * The widest width ≤ `widthMm` at which every module is a whole number of printer dots; null when there is nothing to
 * snap (no printer, a 2D code) or the box is narrower than one dot per module (then it stays as it is).
 */
export function snapToDots(units: number, widthMm: number | null, dpi: number | null, linear: boolean): number | null {
  if (!linear || !dpi || !widthMm || units <= 0) return null;
  const modules = units / UNITS_PER_MODULE;
  const dotsPerModule = Math.floor((widthMm / 25.4) * dpi / modules);
  if (dotsPerModule < 1) return null;
  return Math.round((dotsPerModule * modules / dpi) * 25.4 * 1000) / 1000;
}
