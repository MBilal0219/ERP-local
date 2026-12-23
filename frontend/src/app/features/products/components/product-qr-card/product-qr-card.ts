import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Barcode } from '../../../../shared/components/barcode/barcode';
import { systemQr } from '../../data-access/product-qr';

/** The QR card's paper: a 60 × 70 mm label. */
export const QR_PAPER = { widthMm: 60, heightMm: 70 };

/** A product's system QR on one card (item master "Print QR"), with its name and SKU; black on white, outside the app's theme. */
@Component({
  selector: 'app-product-qr-card',
  imports: [Barcode],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col items-center gap-1 bg-white p-[4mm] text-center text-black" style="width: 60mm; height: 70mm">
      <app-barcode [value]="qr()" symbology="QrCode" size="fill" [showText]="false" style="width: 50mm; height: 50mm" />
      <span class="w-full truncate text-[9pt] font-semibold">{{ product().name }}</span>
      <span class="font-mono text-[8pt]">{{ product().sku }}</span>
    </div>
  `,
})
export class ProductQrCard {
  readonly product = input.required<{ id: string; sku: string; name: string }>();
  /** The primary barcode; null puts the SKU in the QR. */
  readonly barcode = input<string | null>(null);

  protected readonly qr = computed(() => systemQr(this.product(), this.barcode()));
}
