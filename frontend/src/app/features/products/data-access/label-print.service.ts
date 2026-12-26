import { ApplicationRef, ComponentRef, createComponent, EnvironmentInjector, inject, Injectable, Type } from '@angular/core';
import { LabelSheet, LabelSheetJob, PrinterCalibration } from '../components/label-sheet/label-sheet';
import { LabelDesign, PrinterProfile } from './labels.api';

/** Codes are drawn after the page renders; a print waits for all of them, but not forever. */
const DRAW_TIMEOUT_MS = 20_000;
/** A browser that prints without blocking (and never says when it is done) is cleaned up after this. */
const CLEANUP_FALLBACK_MS = 120_000;
const ROOT_ID = 'label-print-root';

export interface PrintJob extends LabelSheetJob {
  printer: PrinterProfile | null;
  logo: string | null;
  logoPercent: number;
}

/** The paper size for the browser's print dialog (@page): a sheet's page, else one label. */
export function paperSize(design: LabelDesign, widthMm: number, heightMm: number): { widthMm: number; heightMm: number } {
  return design.sheet.layout === 'Sheet'
    ? { widthMm: design.sheet.pageWidthMm, heightMm: design.sheet.pageHeightMm }
    : { widthMm, heightMm };
}

/** Standard sizes of the calibration page: A4 for a sheet printer, else 50 × 25 mm (or the receipt width). */
export function calibrationSize(printer: PrinterProfile): { widthMm: number; heightMm: number } {
  switch (printer.kind) {
    case 'Sheet':
      return { widthMm: 210, heightMm: 297 };
    case 'Receipt58':
      return { widthMm: 58, heightMm: 40 };
    case 'Receipt80':
      return { widthMm: 80, heightMm: 40 };
    default:
      return { widthMm: 50, heightMm: 25 };
  }
}

/**
 * The one piece that prints labels (module 06b step 3 §7): every print button and the Print labels screen hand it a
 * template and the labels. It renders them at their real size in mm outside the app, sets the exact @page size, waits
 * until every code is drawn, opens the browser's print dialog and cleans up afterwards.
 */
@Injectable({ providedIn: 'root' })
export class LabelPrintService {
  private readonly appRef = inject(ApplicationRef);
  private readonly injector = inject(EnvironmentInjector);
  private busy = false;

  async print(job: PrintJob): Promise<void> {
    const paper = paperSize(job.design, job.widthMm, job.heightMm);
    await this.run(LabelSheet, paper, (ref) => {
      ref.setInput('job', { widthMm: job.widthMm, heightMm: job.heightMm, design: job.design, labels: job.labels });
      ref.setInput('printer', job.printer);
      ref.setInput('logo', job.logo);
      ref.setInput('logoPercent', job.logoPercent);
    });
  }

  /** Prints the calibration page on a printer's paper, moved by its offset. */
  async calibrate(printer: PrinterProfile): Promise<void> {
    const size = calibrationSize(printer);
    await this.run(PrinterCalibration, size, (ref) => {
      ref.setInput('widthMm', size.widthMm);
      ref.setInput('heightMm', size.heightMm);
      ref.setInput('offsetX', printer.offsetXMm);
      ref.setInput('offsetY', printer.offsetYMm);
      ref.setInput('name', printer.name);
    });
  }

  /** Prints any page-sized component (the product info sheet, a QR card) on paper of this size, the same way labels print. */
  printPage<T>(type: Type<T>, paper: { widthMm: number; heightMm: number }, setup: (ref: ComponentRef<T>) => void): Promise<void> {
    return this.run(type, paper, setup);
  }

  private async run<T>(type: Type<T>, paper: { widthMm: number; heightMm: number }, setup: (ref: ComponentRef<T>) => void): Promise<void> {
    if (this.busy) throw new Error('A print is already open.');
    this.busy = true;
    const host = document.createElement('div');
    host.id = ROOT_ID;
    document.body.appendChild(host);
    const style = document.createElement('style');
    style.textContent = pageCss(paper.widthMm, paper.heightMm);
    document.head.appendChild(style);
    const ref = createComponent(type, { environmentInjector: this.injector, hostElement: host });
    this.appRef.attachView(ref.hostView);
    const cleanup = () => {
      this.appRef.detachView(ref.hostView);
      ref.destroy();
      host.remove();
      style.remove();
      this.busy = false;
    };
    try {
      setup(ref);
      ref.changeDetectorRef.detectChanges();
      await drawn(host);
      await document.fonts?.ready;
      await new Promise((resolve) => requestAnimationFrame(() => resolve(null)));
    } catch (error) {
      cleanup();
      throw error;
    }
    await new Promise<void>((resolve) => {
      let finished = false;
      const done = () => {
        if (finished) return;
        finished = true;
        window.removeEventListener('afterprint', done);
        cleanup();
        resolve();
      };
      window.addEventListener('afterprint', done);
      setTimeout(done, CLEANUP_FALLBACK_MS);
      window.print();
    });
  }
}

/** Exact paper, no browser margins; on screen the labels stay out of sight, in print only they show. */
function pageCss(widthMm: number, heightMm: number): string {
  return `
@page { size: ${widthMm}mm ${heightMm}mm; margin: 0; @top-center { content: ''; } @bottom-center { content: ''; } }
@media screen { #${ROOT_ID} { position: fixed; left: -100000px; top: 0; pointer-events: none; } }
@media print {
  html, body { margin: 0 !important; padding: 0 !important; background: #fff !important; height: auto !important; overflow: visible !important; }
  body > *:not(#${ROOT_ID}) { display: none !important; }
  #${ROOT_ID} { display: block !important; position: static !important; }
}`;
}

/** Waits until every code on the pages is drawn (or failed) and every image has loaded. */
async function drawn(host: HTMLElement): Promise<void> {
  const started = Date.now();
  for (;;) {
    const codes = Array.from(host.querySelectorAll('app-barcode'));
    const pending = codes.filter((c) => !c.querySelector('svg') && !c.textContent?.includes('Cannot draw')).length;
    const images = Array.from(host.querySelectorAll('img')).filter((i) => !i.complete).length;
    if (pending === 0 && images === 0) return;
    if (Date.now() - started > DRAW_TIMEOUT_MS) throw new Error('The labels took too long to draw. Try fewer labels at a time.');
    await new Promise((resolve) => setTimeout(resolve, 50));
  }
}
