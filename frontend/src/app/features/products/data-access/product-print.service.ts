import { inject, Injectable } from '@angular/core';
import { toast } from '@spartan-ng/brain/sonner';
import { firstValueFrom } from 'rxjs';
import { problemMessage } from '../../../core/http/problem';
import { ProductSheet, QR_PAPER, SHEET_PAPER } from '../components/product-sheet/product-sheet';
import { BarcodesApi } from './barcodes.api';
import { LabelPrintService } from './label-print.service';
import { ProductsApi } from './products.api';

/** Product info print and Print QR, from the item list and the product form alike. */
@Injectable({ providedIn: 'root' })
export class ProductPrintService {
  private readonly api = inject(ProductsApi);
  private readonly barcodes = inject(BarcodesApi);
  private readonly printer = inject(LabelPrintService);

  async print(productId: string, qrOnly = false): Promise<void> {
    try {
      const product = await firstValueFrom(this.api.get(productId));
      const [image, codes] = await Promise.all([
        !qrOnly && product.hasImage ? firstValueFrom(this.api.image(productId)) : Promise.resolve(null),
        firstValueFrom(this.barcodes.list(productId)).catch(() => []),
      ]);
      const def = product.variants.find((v) => v.isDefault)?.id;
      const primary = codes.find((c) => c.isActive && c.isPrimary && c.variantId === def && !c.productUnitId) ?? null;
      await this.printer.printPage(ProductSheet, qrOnly ? QR_PAPER : SHEET_PAPER, (ref) => {
        ref.setInput('product', product);
        ref.setInput('image', image?.dataUrl ?? null);
        ref.setInput('barcode', primary?.code ?? null);
        ref.setInput('qrOnly', qrOnly);
      });
    } catch (error) {
      toast.error(qrOnly ? 'Could not print the QR' : 'Could not print the product', { description: problemMessage(error) });
    }
  }
}
