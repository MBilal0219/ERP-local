import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { LabelData, LabelDesign, PrinterProfile } from '../../data-access/labels.api';
import { LabelView } from '../label-view/label-view';

/** What a print lays out: the template's size and design, and one label's data per label printed (copies expanded). */
export interface LabelSheetJob {
  widthMm: number;
  heightMm: number;
  design: LabelDesign;
  labels: LabelData[];
}

interface Cell {
  x: number;
  y: number;
  data: LabelData;
}

export interface SheetPage {
  widthMm: number;
  heightMm: number;
  cells: Cell[];
}

/**
 * Lays labels out on pages (module 06b step 3): a roll gets one page per label, the label's own size; an A4 sheet gets
 * the template's grid (columns × rows, gaps, margins). The printer's offset moves everything, and its dpi rounds bars to
 * whole dots. The same pages are previewed on the Print labels screen and sent to the browser's print.
 */
export function layoutPages(job: LabelSheetJob, maxPages: number | null = null): SheetPage[] {
  const sheet = job.design.sheet;
  const pages: SheetPage[] = [];
  if (sheet.layout === 'Sheet') {
    const perPage = Math.max(1, sheet.columns * sheet.rows);
    for (let start = 0; start < job.labels.length; start += perPage) {
      if (maxPages !== null && pages.length >= maxPages) break;
      const cells = job.labels.slice(start, start + perPage).map((data, i) => ({
        x: sheet.marginLeftMm + (i % sheet.columns) * (job.widthMm + sheet.gapXMm),
        y: sheet.marginTopMm + Math.floor(i / sheet.columns) * (job.heightMm + sheet.gapYMm),
        data,
      }));
      pages.push({ widthMm: sheet.pageWidthMm, heightMm: sheet.pageHeightMm, cells });
    }
  } else {
    for (const data of maxPages === null ? job.labels : job.labels.slice(0, maxPages)) {
      pages.push({ widthMm: job.widthMm, heightMm: job.heightMm, cells: [{ x: 0, y: 0, data }] });
    }
  }
  return pages;
}

/** Sheets of an A4 layout, or labels on a roll, for a number of labels. */
export function pageCount(design: LabelDesign, labels: number): number {
  const s = design.sheet;
  return s.layout === 'Sheet' ? Math.ceil(labels / Math.max(1, s.columns * s.rows)) : labels;
}

@Component({
  selector: 'app-label-sheet',
  imports: [LabelView],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  styles: `
    .label-page { break-after: page; break-inside: avoid; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
    .label-page:last-child { break-after: auto; }
  `,
  template: `
    @for (page of pages(); track $index) {
      <div class="label-page relative overflow-hidden bg-white" [class.shadow-sm]="framed()" [class.ring-1]="framed()" [class.ring-black/10]="framed()"
        [class.mb-3]="framed()" [style.width.mm]="page.widthMm" [style.height.mm]="page.heightMm" data-label-page>
        @for (cell of page.cells; track $index) {
          <app-label-view class="absolute" [style.left.mm]="cell.x + offsetX()" [style.top.mm]="cell.y + offsetY()" [widthMm]="job().widthMm"
            [heightMm]="job().heightMm" [design]="job().design" [data]="cell.data" [logo]="logo()" [logoPercent]="logoPercent()" [dpi]="dpi()" />
        }
      </div>
    }
  `,
})
export class LabelSheet {
  readonly job = input.required<LabelSheetJob>();
  readonly printer = input<PrinterProfile | null>(null);
  readonly logo = input<string | null>(null);
  readonly logoPercent = input(16);
  /** Preview: only the first pages, each with a frame. */
  readonly maxPages = input<number | null>(null);
  readonly framed = input(false);

  protected readonly pages = computed(() => layoutPages(this.job(), this.maxPages()));
  protected readonly offsetX = computed(() => this.printer()?.offsetXMm ?? 0);
  protected readonly offsetY = computed(() => this.printer()?.offsetYMm ?? 0);
  protected readonly dpi = computed(() => this.printer()?.dpi ?? null);
}

/**
 * The calibration page: a frame 1 mm inside the paper, a cross at its centre and marks every 5 mm along the top and
 * left edge, all moved by the printer's offset. Print it, see how far the frame is off, and correct the offset.
 */
@Component({
  selector: 'app-printer-calibration',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <div class="relative overflow-hidden bg-white text-black" [style.width.mm]="widthMm()" [style.height.mm]="heightMm()" data-label-page>
      <div class="absolute" [style.left.mm]="offsetX()" [style.top.mm]="offsetY()" [style.width.mm]="widthMm()" [style.height.mm]="heightMm()">
        <div class="absolute border-black" style="border-width: 0.3mm" [style.left.mm]="1" [style.top.mm]="1"
          [style.width.mm]="widthMm() - 2" [style.height.mm]="heightMm() - 2"></div>
        @for (x of ticksX(); track x) {
          <div class="absolute bg-black" [style.left.mm]="x" [style.top.mm]="1" style="width: 0.2mm" [style.height.mm]="x % 10 === 0 ? 3 : 1.5"></div>
        }
        @for (y of ticksY(); track y) {
          <div class="absolute bg-black" [style.top.mm]="y" [style.left.mm]="1" style="height: 0.2mm" [style.width.mm]="y % 10 === 0 ? 3 : 1.5"></div>
        }
        <div class="absolute bg-black" style="height: 0.2mm" [style.left.mm]="widthMm() / 2 - 4" [style.top.mm]="heightMm() / 2" [style.width.mm]="8"></div>
        <div class="absolute bg-black" style="width: 0.2mm" [style.top.mm]="heightMm() / 2 - 4" [style.left.mm]="widthMm() / 2" [style.height.mm]="8"></div>
        <div class="absolute text-center" style="font: 6pt ui-monospace, monospace" [style.left.mm]="0" [style.width.mm]="widthMm()"
          [style.top.mm]="heightMm() / 2 + 5">{{ name() }} · {{ widthMm() }}×{{ heightMm() }} mm · offset {{ offsetX() }}, {{ offsetY() }}</div>
      </div>
    </div>
  `,
})
export class PrinterCalibration {
  readonly widthMm = input.required<number>();
  readonly heightMm = input.required<number>();
  readonly offsetX = input(0);
  readonly offsetY = input(0);
  readonly name = input('');

  protected readonly ticksX = computed(() => ticks(this.widthMm()));
  protected readonly ticksY = computed(() => ticks(this.heightMm()));
}

function ticks(lengthMm: number): number[] {
  const out: number[] = [];
  for (let v = 5; v < lengthMm - 1; v += 5) out.push(v);
  return out;
}
