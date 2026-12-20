import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, inject, input, output, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBarcode, lucideImage, lucideQrCode } from '@ng-icons/lucide';
import { DRAG_TYPE, DragPayload, ReportBand, ReportElement, round } from '../reports.model';

/** A change to the band: `merge` folds it into the last undo step (still dragging). */
export interface BandChange {
  band: ReportBand;
  merge: boolean;
}

export interface BandDrop {
  payload: DragPayload;
  x: number;
  y: number;
}

type Mode = 'move' | 'resize' | 'resize-x' | 'resize-y';

/** pt → mm */
const PT = 25.4 / 72;

/**
 * One band of a report on the design page, drawn at `scale` px per mm. Elements are moved and resized with the mouse
 * (snapped to half a millimetre; Alt = free), the band's height with the handle under it, and things are dropped on it
 * from the left panel. The band grows to hold what is placed below its bottom. What a field shows is the parent's
 * `describe` (its label), not data: the Preview draws the real thing.
 */
@Component({
  selector: 'app-band-canvas',
  imports: [NgIcon],
  providers: [provideIcons({ lucideBarcode, lucideImage, lucideQrCode })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  styles: `
    @font-face { font-family: 'Noto Nastaliq Urdu'; src: url('/fonts/NotoNastaliqUrdu.ttf') format('truetype'); font-display: swap; }
    .band { position: relative; background-image: radial-gradient(circle, color-mix(in oklab, var(--muted-foreground) 22%, transparent) 0.6px, transparent 0.7px); }
    .el { position: absolute; cursor: move; user-select: none; overflow: hidden; line-height: 1.25; }
    .el.sel { outline: 1.5px solid var(--primary); outline-offset: 0; overflow: visible; z-index: 2; }
    .el:not(.sel):hover { outline: 1px dashed color-mix(in oklab, var(--primary) 60%, transparent); }
    .h { position: absolute; width: 8px; height: 8px; background: var(--background); border: 1.5px solid var(--primary); border-radius: 2px; }
    .ur { font-family: 'Noto Nastaliq Urdu', serif; line-height: 1.75; }
    .grow { position: absolute; left: 0; right: 0; bottom: -4px; height: 8px; cursor: ns-resize; z-index: 3; }
    .grow:hover::after, .grow.on::after { content: ''; position: absolute; left: 0; right: 0; top: 3px; border-top: 2px solid var(--primary); }
  `,
  template: `
    <div class="band" [style.width.px]="width() * scale()" [style.height.px]="band().height * scale()" [style.background-color]="band().fill || null"
      [style.background-size.px]="scale() * 5" (pointerdown)="select.emit(null)" (dragover)="over($event)" (drop)="drop($event)"
      [attr.data-testid]="'band-' + key()">
      @for (e of band().elements; track e.id) {
        <div class="el" [class.sel]="e.id === selected()" [style.left.px]="e.x * scale()" [style.top.px]="e.y * scale()"
          [style.width.px]="(e.type === 'Line' && e.vertical ? 1 : e.w) * scale()"
          [style.height.px]="(e.type === 'Line' && !e.vertical ? 1 : e.h) * scale()"
          [style.min-height.px]="e.type === 'Line' ? 4 : null"
          (pointerdown)="down($event, e, 'move')" (dblclick)="edit.emit(e.id)" [attr.data-testid]="'el-' + e.id" [attr.title]="describe()(e)">
          @switch (e.type) {
            @case ('Line') {
              <div [style.border-top]="e.vertical ? null : stroke(e)" [style.border-left]="e.vertical ? stroke(e) : null"
                [style.height.px]="e.vertical ? e.h * scale() : 0" [style.margin-top.px]="e.vertical ? 0 : 1"></div>
            }
            @case ('Box') {
              <div class="size-full" [style.border]="e.border > 0 ? stroke(e) : '1px dashed var(--border)'" [style.background]="e.fill || null"
                [style.border-radius.px]="e.radius * scale()"></div>
            }
            @case ('Image') {
              <div class="text-muted-foreground bg-muted/60 flex size-full items-center justify-center gap-1 text-[10px]">
                <ng-icon name="lucideImage" size="14" /> {{ e.image === 'logo' ? 'Logo' : 'Picture' }}
              </div>
            }
            @case ('Qr') {
              <div class="text-muted-foreground bg-muted/60 flex size-full items-center justify-center"><ng-icon name="lucideQrCode" size="18" /></div>
            }
            @case ('Barcode') {
              <div class="text-muted-foreground bg-muted/60 flex size-full items-center justify-center"><ng-icon name="lucideBarcode" size="18" /></div>
            }
            @default {
              <div class="size-full whitespace-pre-wrap" [class.ur]="e.font === 'Urdu'" [style.font-size.px]="fontPx(e)" [style.font-weight]="e.bold ? 700 : 400"
                [style.font-style]="e.italic ? 'italic' : null" [style.text-decoration]="e.underline ? 'underline' : null"
                [style.color]="e.color || null" [style.text-align]="e.align.toLowerCase()" [style.background]="e.fill || null"
                [style.padding.px]="e.padding * scale()" [style.border]="e.border > 0 ? stroke(e) : null" [style.border-radius.px]="e.radius * scale()"
                [style.font-family]="family(e)" [attr.dir]="e.type === 'Field' ? 'auto' : e.dir === 'Rtl' ? 'rtl' : e.dir === 'Ltr' ? 'ltr' : 'auto'"
                [style.display]="e.vAlign === 'Top' ? null : 'flex'" [style.flex-direction]="'column'"
                [style.justify-content]="e.vAlign === 'Middle' ? 'center' : e.vAlign === 'Bottom' ? 'flex-end' : null"
                [class.text-primary]="e.type === 'Field' && !e.color">{{ describe()(e) }}</div>
            }
          }
          @if (e.id === selected()) {
            <span class="h" style="right:-5px;bottom:-5px;cursor:nwse-resize" (pointerdown)="down($event, e, 'resize')"></span>
            <span class="h" style="right:-5px;top:calc(50% - 4px);cursor:ew-resize" (pointerdown)="down($event, e, 'resize-x')"></span>
            @if (e.type !== 'Line' || e.vertical) {
              <span class="h" style="left:calc(50% - 4px);bottom:-5px;cursor:ns-resize" (pointerdown)="down($event, e, 'resize-y')"></span>
            }
          }
        </div>
      }
      <div class="grow" [class.on]="growing()" (pointerdown)="grow($event)" title="Drag to change the band's height" aria-hidden="true"></div>
    </div>
  `,
})
export class BandCanvas {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly key = input.required<string>();
  readonly band = input.required<ReportBand>();
  /** The band's width in mm (the template's content width). */
  readonly width = input.required<number>();
  /** px per mm */
  readonly scale = input(3);
  readonly selected = input<string | null>(null);
  /** The theme's text size in pt, for elements without their own. */
  readonly baseSize = input(9);
  readonly describe = input<(e: ReportElement) => string>((e) => e.text ?? '');

  readonly select = output<string | null>();
  readonly edit = output<string>();
  readonly change = output<BandChange>();
  readonly dropped = output<BandDrop>();

  protected readonly growing = signal(false);
  private stop: (() => void) | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.stop?.());
  }

  protected fontPx(e: ReportElement): number {
    return (e.size ?? this.baseSize()) * PT * this.scale();
  }

  protected family(e: ReportElement): string | null {
    switch (e.font) {
      case 'Serif': return 'Georgia, "Times New Roman", serif';
      case 'Mono': return 'Consolas, "Courier New", monospace';
      case 'Narrow': return '"Arial Narrow", "Roboto Condensed", sans-serif';
      case 'Urdu': return "'Noto Nastaliq Urdu', serif";
      default: return null;
    }
  }

  protected stroke(e: ReportElement): string {
    const px = Math.max(1, (e.border > 0 ? e.border : 0.3) * this.scale());
    return `${px}px ${e.borderStyle.toLowerCase()} ${e.borderColor || 'currentColor'}`;
  }

  /** Moving or resizing an element with the mouse; the first change is a new undo step, the rest fold into it. */
  protected down(ev: PointerEvent, el: ReportElement, mode: Mode): void {
    if (ev.button !== 0) return;
    ev.stopPropagation();
    ev.preventDefault();
    this.select.emit(el.id);
    const start = { x: ev.clientX, y: ev.clientY };
    let moved = false;
    this.track((e) => {
      if (!moved && Math.abs(e.clientX - start.x) + Math.abs(e.clientY - start.y) < 3) return;
      const k = this.scale();
      const dx = (e.clientX - start.x) / k;
      const dy = (e.clientY - start.y) / k;
      const snap = (v: number) => (e.altKey ? round(v) : Math.round(v * 2) / 2);
      const width = this.width();
      let next: ReportElement;
      if (mode === 'move') {
        next = { ...el, x: Math.min(Math.max(0, snap(el.x + dx)), round(Math.max(0, width - el.w))), y: Math.max(0, snap(el.y + dy)) };
      } else {
        const w = mode === 'resize-y' ? el.w : Math.min(Math.max(1, snap(el.w + dx)), round(width - el.x));
        const h = mode === 'resize-x' ? el.h : Math.max(el.type === 'Line' ? 0.1 : 1, snap(el.h + dy));
        next = { ...el, w, h: el.type === 'Line' && !el.vertical ? el.h : h };
      }
      this.emit(next, moved);
      moved = true;
    });
  }

  /** The handle under the band: its height, never above what it holds. */
  protected grow(ev: PointerEvent): void {
    if (ev.button !== 0) return;
    ev.stopPropagation();
    ev.preventDefault();
    const startY = ev.clientY;
    const band = this.band();
    const min = Math.max(0, ...band.elements.map((e) => e.y + (e.type === 'Line' && !e.vertical ? 0.5 : e.h)));
    let moved = false;
    this.growing.set(true);
    this.track(
      (e) => {
        const h = Math.max(round(min), Math.round((band.height + (e.clientY - startY) / this.scale()) * 2) / 2);
        if (h === this.band().height) return;
        this.change.emit({ band: { ...this.band(), height: h }, merge: moved });
        moved = true;
      },
      () => this.growing.set(false),
    );
  }

  protected over(ev: DragEvent): void {
    if (ev.dataTransfer?.types.includes(DRAG_TYPE)) {
      ev.preventDefault();
      ev.dataTransfer.dropEffect = 'copy';
    }
  }

  protected drop(ev: DragEvent): void {
    const raw = ev.dataTransfer?.getData(DRAG_TYPE);
    if (!raw) return;
    ev.preventDefault();
    const rect = (this.host.nativeElement.querySelector('.band') as HTMLElement).getBoundingClientRect();
    const k = this.scale();
    this.dropped.emit({
      payload: JSON.parse(raw) as DragPayload,
      x: Math.max(0, Math.round(((ev.clientX - rect.left) / k) * 2) / 2),
      y: Math.max(0, Math.round(((ev.clientY - rect.top) / k) * 2) / 2),
    });
  }

  /** The band with this element changed, grown to hold it. */
  private emit(next: ReportElement, merge: boolean): void {
    const band = this.band();
    const bottom = next.y + (next.type === 'Line' && !next.vertical ? 0.5 : next.h);
    this.change.emit({
      band: { ...band, height: Math.max(band.height, round(bottom)), elements: band.elements.map((x) => (x.id === next.id ? next : x)) },
      merge,
    });
  }

  private track(move: (e: PointerEvent) => void, done?: () => void): void {
    this.stop?.();
    const up = () => {
      this.stop?.();
      done?.();
    };
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', up);
    window.addEventListener('pointercancel', up);
    this.stop = () => {
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerup', up);
      window.removeEventListener('pointercancel', up);
      this.stop = null;
    };
  }
}
