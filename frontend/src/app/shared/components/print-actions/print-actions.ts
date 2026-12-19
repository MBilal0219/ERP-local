import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFileDown, lucidePrinter } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { PrintService, PrintTarget } from '../../../core/print/print.service';

/**
 * Print and PDF buttons for a document (module 01d). The paper, copies, letterhead and terms come from
 * Administration → Print settings.
 */
@Component({
  selector: 'app-print-actions',
  imports: [NgIcon, HlmButtonImports, HlmSpinnerImports],
  providers: [provideIcons({ lucidePrinter, lucideFileDown })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'contents' },
  template: `
    <button hlmBtn variant="outline" type="button" [disabled]="busy() !== null" (click)="print()" data-testid="print">
      @if (busy() === 'print') {
        <hlm-spinner />
      } @else {
        <ng-icon name="lucidePrinter" />
      }
      Print
    </button>
    <button hlmBtn variant="outline" type="button" [disabled]="busy() !== null" (click)="pdf()" data-testid="print-pdf">
      @if (busy() === 'pdf') {
        <hlm-spinner />
      } @else {
        <ng-icon name="lucideFileDown" />
      }
      PDF
    </button>
  `,
})
export class PrintActions {
  private readonly printer = inject(PrintService);

  readonly doc = input.required<PrintTarget['doc']>();
  readonly id = input.required<string>();
  /** The PDF's file name (without .pdf), e.g. the document's number. */
  readonly fileName = input.required<string>();

  protected readonly busy = signal<'print' | 'pdf' | null>(null);

  protected async print(): Promise<void> {
    this.busy.set('print');
    try {
      if ((await this.printer.print({ doc: this.doc(), id: this.id() })) === 'blocked')
        toast.error('The browser blocked the print window. Allow pop-ups for this site.');
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(null);
    }
  }

  protected async pdf(): Promise<void> {
    this.busy.set('pdf');
    try {
      await this.printer.download({ doc: this.doc(), id: this.id() }, this.fileName());
      toast.success(`${this.fileName()}.pdf downloaded`);
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(null);
    }
  }
}
