import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { drawCode, drawError, isSquare, logoSide } from './barcode-render';

export type BarcodeSize = 'xs' | 'sm' | 'md' | 'lg';

const LINEAR: Record<BarcodeSize, string> = { xs: 'h-8 w-24', sm: 'h-12 w-36', md: 'h-20 w-56', lg: 'h-28 w-80' };
const SQUARE: Record<BarcodeSize, string> = { xs: 'size-8', sm: 'size-16', md: 'size-32', lg: 'size-48' };

/**
 * One barcode or QR code, drawn in the browser (module 06b). A QR code can carry the company logo in its centre, on a
 * white pad covering at most 20% of the code; it is then drawn with error correction H so it still scans.
 * Always on white, so it reads in dark mode too.
 *
 *   <app-barcode [value]="code" symbology="QrCode" [logo]="logoUrl" [logoPercent]="16" size="md" />
 */
@Component({
  selector: 'app-barcode',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-flex' },
  template: `
    <div class="relative overflow-hidden rounded-sm bg-white p-1" [class]="boxClass()" role="img" [attr.aria-label]="label()">
      @if (error(); as text) {
        <span class="text-destructive flex size-full items-center justify-center text-center text-[11px] leading-tight" [title]="text">Cannot draw</span>
      } @else if (svg(); as markup) {
        <div class="size-full" [innerHTML]="markup"></div>
        @if (showLogo()) {
          <div class="absolute top-1/2 left-1/2 flex -translate-x-1/2 -translate-y-1/2 items-center justify-center bg-white" [style.padding.%]="logoWidth() / 10" [style.width.%]="logoWidth()" [style.height.%]="logoWidth()">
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

  protected readonly svg = signal<SafeHtml | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly showLogo = computed(() => this.symbology() === 'QrCode' && !!this.logo());
  protected readonly logoWidth = computed(() => logoSide(this.logoPercent()) * 100);
  protected readonly boxClass = computed(() => (isSquare(this.symbology()) ? SQUARE : LINEAR)[this.size()]);
  protected readonly label = computed(() => `${this.symbology() === 'QrCode' ? 'QR code' : 'Barcode'} ${this.value()}`);

  constructor() {
    effect((onCleanup) => {
      const value = this.value();
      const symbology = this.symbology();
      const withLogo = this.showLogo();
      let current = true;
      onCleanup(() => (current = false));
      if (!value) {
        this.svg.set(null);
        return;
      }
      drawCode(value, symbology, withLogo).then(
        // bwip-js output: paths and rects only, made from the code, never from user markup
        (drawn) => current && (this.error.set(null), this.svg.set(this.sanitizer.bypassSecurityTrustHtml(drawn.svg))),
        (e) => current && (this.svg.set(null), this.error.set(drawError(e))),
      );
    });
  }
}
