import { ChangeDetectionStrategy, Component, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideScanBarcode } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { HlmInputGroupImports } from '@spartan-ng/helm/input-group';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { BarcodesApi } from '../../data-access/barcodes.api';
import { ProductLookup } from '../../data-access/products.api';

/**
 * Scan or type a code (a barcode, or a product's or variant's SKU) and press Enter: emits what it points at, so a form adds
 * the line with the right colour or size, and for a pack's code (module 06b) in that pack. A barcode scanner types the code and Enter, so it works with any USB or Bluetooth scanner.
 * The box clears and keeps focus for the next scan.
 */
@Component({
  selector: 'app-code-scan',
  imports: [NgIcon, HlmInputGroupImports, HlmSpinnerImports],
  providers: [provideIcons({ lucideScanBarcode })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-1' },
  template: `
    <div hlmInputGroup [class]="widthClass()">
      <div hlmInputGroupAddon><ng-icon name="lucideScanBarcode" size="16" /></div>
      <input #box hlmInputGroupInput type="search" autocomplete="off" [attr.aria-label]="label()" [placeholder]="label()" [disabled]="disabled()"
        [attr.data-testid]="testId()" (keydown.enter)="$event.preventDefault(); find(box.value)" (input)="message.set(null)" />
      @if (busy()) {
        <div hlmInputGroupAddon align="inline-end"><hlm-spinner class="size-4" /></div>
      }
    </div>
    @if (message(); as text) {
      <p class="text-destructive text-xs" role="alert">{{ text }}</p>
    }
  `,
})
export class CodeScan {
  private readonly api = inject(BarcodesApi);
  private readonly box = viewChild.required<ElementRef<HTMLInputElement>>('box');

  readonly label = input('Scan or type a code');
  readonly disabled = input(false);
  readonly widthClass = input('w-full sm:w-72');
  readonly testId = input('code-scan');
  readonly found = output<ProductLookup>();

  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);

  protected async find(raw: string): Promise<void> {
    const code = raw.trim();
    if (!code || this.busy()) return;
    this.busy.set(true);
    this.message.set(null);
    try {
      const hit = await firstValueFrom(this.api.lookup(code));
      this.box().nativeElement.value = '';
      this.found.emit(hit);
    } catch (error) {
      this.message.set(error instanceof HttpErrorResponse && error.status === 404 ? `Nothing has the code ${code}.` : problemMessage(error));
      this.box().nativeElement.select();
    } finally {
      this.busy.set(false);
      this.box().nativeElement.focus();
    }
  }
}
