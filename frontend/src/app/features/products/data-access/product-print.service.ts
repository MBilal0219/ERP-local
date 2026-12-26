import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { toast } from '@spartan-ng/brain/sonner';
import { firstValueFrom } from 'rxjs';
import { problemMessage } from '../../../core/http/problem';
import { PrintedDocument, PrintService } from '../../../core/print/print.service';
import { ProductQrCard, QR_PAPER } from '../components/product-qr-card/product-qr-card';
import { BarcodesApi } from './barcodes.api';
import { LabelPrintService } from './label-print.service';
import { ProductsApi } from './products.api';

/** Product info print (the print engine, on the company's letterhead) and Print QR, from the item list and the product form alike. */
@Injectable({ providedIn: 'root' })
export class ProductPrintService {
  private readonly api = inject(ProductsApi);
  private readonly barcodes = inject(BarcodesApi);
  private readonly printer = inject(LabelPrintService);
  private readonly http = inject(HttpClient);
  private readonly engine = inject(PrintService);

  /** The profile on the letterhead. The window opens at once (still the user's click), then fills. */
  async printProfile(productId: string): Promise<void> {
    const win = this.engine.open();
    if (!win) return void toast.error('The browser blocked the print window', { description: 'Allow pop-ups for this site and try again.' });
    try {
      await this.engine.fill(win, await firstValueFrom(this.http.post<PrintedDocument>(`/api/print/products/${productId}`, {})));
    } catch (error) {
      win.close();
      toast.error('Could not print the product', { description: problemMessage(error) });
    }
  }

  /** The system QR on a 60 × 70 mm card, through the label printing. */
  async printQr(productId: string): Promise<void> {
    try {
      const product = await firstValueFrom(this.api.get(productId));
      const codes = await firstValueFrom(this.barcodes.list(productId)).catch(() => []);
      const def = product.variants.find((v) => v.isDefault)?.id;
      const primary = codes.find((c) => c.isActive && c.isPrimary && c.variantId === def && !c.productUnitId) ?? null;
      await this.printer.printPage(ProductQrCard, QR_PAPER, (ref) => {
        ref.setInput('product', product);
        ref.setInput('barcode', primary?.code ?? null);
      });
    } catch (error) {
      toast.error('Could not print the QR', { description: problemMessage(error) });
    }
  }
}
