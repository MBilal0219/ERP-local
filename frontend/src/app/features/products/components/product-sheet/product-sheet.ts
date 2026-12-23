import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Barcode } from '../../../../shared/components/barcode/barcode';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { PRODUCT_TYPES, Product } from '../../data-access/products.api';
import { systemQr } from '../../data-access/product-qr';
import { formatQty } from '../../data-access/units.api';

/** Paper of the two prints: the info sheet on A4, the QR card on a 60 × 70 mm label. */
export const SHEET_PAPER = { widthMm: 210, heightMm: 297 };
export const QR_PAPER = { widthMm: 60, heightMm: 70 };

/**
 * A product printed (item master "Product info print" and "Print QR"): every field, its units and prices, colours and sizes,
 * the barcode and the system QR; or, with qrOnly, one QR card. Printed black on white, outside the app's theme.
 */
@Component({
  selector: 'app-product-sheet',
  imports: [Barcode],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = product();
    @if (qrOnly()) {
      <div class="flex flex-col items-center gap-1 bg-white p-[4mm] text-center text-black" style="width: 60mm; height: 70mm">
        <app-barcode [value]="qr()" symbology="QrCode" size="fill" [showText]="false" style="width: 50mm; height: 50mm" />
        <span class="w-full truncate text-[9pt] font-semibold">{{ p.name }}</span>
        <span class="font-mono text-[8pt]">{{ p.sku }}</span>
      </div>
    } @else {
      <div class="flex flex-col gap-[5mm] bg-white p-[14mm] text-[10pt] leading-snug text-black" style="width: 210mm; min-height: 297mm">
        <header class="flex items-start justify-between gap-[6mm] border-b border-black pb-[4mm]">
          <div class="min-w-0">
            <h1 class="text-[16pt] font-bold">{{ p.name }}</h1>
            @if (p.nameUr) {
              <p dir="rtl" lang="ur" class="text-[12pt]">{{ p.nameUr }}</p>
            }
            <p class="font-mono">{{ p.sku }}</p>
          </div>
          @if (image(); as src) {
            <img [src]="src" alt="" class="object-contain" style="width: 35mm; height: 35mm" />
          }
        </header>

        <dl class="grid grid-cols-[auto_1fr_auto_1fr] gap-x-[4mm] gap-y-[1.5mm]">
          @for (f of fields(); track f.label) {
            <dt class="font-semibold">{{ f.label }}</dt>
            <dd>{{ f.value }}</dd>
          }
        </dl>

        <section>
          <h2 class="mb-[2mm] text-[11pt] font-bold">Units and prices</h2>
          <table class="w-full border-collapse">
            <thead>
              <tr class="border-b border-black text-start">
                <th class="py-[1mm] text-start">Unit</th><th class="text-start">One holds</th>
                <th class="text-end">Retail</th><th class="text-end">Wholesale</th><th class="text-end">Dealer</th>
              </tr>
            </thead>
            <tbody>
              @for (u of activeUnits(); track u.id) {
                <tr class="border-b border-black/30">
                  <td class="py-[1mm]">{{ u.code }}{{ u.isBase ? ' (base)' : '' }}</td>
                  <td>{{ u.definition }}</td>
                  <td class="text-end tabular-nums">{{ money(u.retail) }}</td>
                  <td class="text-end tabular-nums">{{ money(u.wholesale) }}</td>
                  <td class="text-end tabular-nums">{{ money(u.dealer) }}</td>
                </tr>
              }
            </tbody>
          </table>
        </section>

        @if (variants().length) {
          <section>
            <h2 class="mb-[2mm] text-[11pt] font-bold">Colours and sizes</h2>
            <p>{{ variants() }}</p>
          </section>
        }

        <section class="mt-auto flex items-end justify-between gap-[6mm] border-t border-black pt-[4mm]">
          <app-barcode [value]="barcode() ?? p.sku" size="md" />
          <div class="flex flex-col items-center gap-[1mm]">
            <app-barcode [value]="qr()" symbology="QrCode" size="sm" [showText]="false" />
            <span class="text-[8pt]">System QR</span>
          </div>
        </section>
      </div>
    }
  `,
})
export class ProductSheet {
  readonly product = input.required<Product>();
  readonly image = input<string | null>(null);
  /** The primary barcode; null prints the SKU as a Code 128. */
  readonly barcode = input<string | null>(null);
  readonly qrOnly = input(false);

  protected readonly qr = computed(() => systemQr(this.product(), this.barcode()));
  protected readonly activeUnits = computed(() => this.product().units.filter((u) => u.isActive));
  protected readonly variants = computed(() =>
    this.product().variants.filter((v) => !v.isDefault && v.isActive).map((v) => `${v.name ?? v.sku} (${v.sku})`).join(' · '));
  protected readonly fields = computed(() => {
    const p = this.product();
    const qty = (v: number | null) => (v === null ? '—' : `${formatQty(v)} ${p.baseUnitCode}`);
    return [
      { label: 'Type', value: PRODUCT_TYPES.find((t) => t.value === p.type)?.label ?? p.type },
      { label: 'Category', value: p.categoryPath ?? '—' },
      { label: 'Family', value: p.familyName ?? '—' },
      { label: 'Brand', value: p.brand ?? '—' },
      { label: 'Base unit', value: p.baseUnitCode },
      { label: 'Weight / piece', value: p.weightPerPieceG === null ? '—' : `${formatQty(p.weightPerPieceG)} g` },
      { label: 'Minimum level', value: qty(p.minimumLevel) },
      { label: 'Reorder level', value: qty(p.reorderLevel) },
      { label: 'Cost rate', value: this.money(p.costRate) },
      { label: 'Tax %', value: p.taxPercent === null ? 'Company rate' : `${formatQty(p.taxPercent)}%` },
      { label: 'H.S. code', value: p.hsCode ?? '—' },
      { label: 'Preferred vendor', value: p.preferredVendorName ?? '—' },
      { label: 'Batches', value: p.isBatchTracked ? 'Tracked' : 'Not tracked' },
      { label: 'Scan required', value: p.scanRequired ? 'Yes' : 'No' },
      { label: 'Status', value: p.isActive ? 'Active' : 'Off' },
      { label: 'External QR', value: p.externalQr ?? '—' },
    ];
  });

  protected money(v: number | null): string {
    return v === null ? '—' : formatMoney(v, '', false);
  }
}
