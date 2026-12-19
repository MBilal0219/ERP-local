import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, input, output, signal, untracked, viewChild } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideAlignCenter, lucideAlignLeft, lucideAlignRight, lucideBuilding2, lucideCopy, lucideGitBranch, lucideImage, lucideLanguages, lucideMapPin,
  lucideMinus, lucidePhone, lucideQrCode, lucideQuote, lucideReceipt, lucideRedo2, lucideTrash2, lucideType, lucideUndo2,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { DesignerHistory } from '../../../products/pages/label-designer/designer-history';
import { Box, boxFrom, clampGroupMove, hitsInBox } from '../../../products/pages/label-designer/designer-selection';
import { CANVAS_WIDTH, ELEMENT_LABELS, ElementAlign, HeaderElement, HeaderElementKind, LetterheadDraft, PrintDesign } from '../print-settings.api';

/** What the designer changes in the design. */
export interface LetterheadLayout {
  elements: HeaderElement[];
  headerHeight: number;
}

const ICONS: Record<HeaderElementKind, string> = {
  Logo: 'lucideImage', Name: 'lucideBuilding2', NameUr: 'lucideLanguages', Tagline: 'lucideQuote', Address: 'lucideMapPin', Contact: 'lucidePhone',
  Tax: 'lucideReceipt', Branch: 'lucideGitBranch', Text: 'lucideType', Line: 'lucideMinus', Qr: 'lucideQrCode',
};

/** Sizes a new element starts with (mm; font px). */
const NEW: Record<HeaderElementKind, Pick<HeaderElement, 'w' | 'h' | 'size' | 'align' | 'bold' | 'accent'>> = {
  Logo: { w: 30, h: 20, size: 0, align: 'Left', bold: false, accent: false },
  Name: { w: 100, h: 9, size: 19, align: 'Left', bold: true, accent: true },
  NameUr: { w: 60, h: 12, size: 18, align: 'Right', bold: false, accent: true },
  Tagline: { w: 100, h: 5, size: 11, align: 'Left', bold: false, accent: false },
  Address: { w: 100, h: 5, size: 10, align: 'Left', bold: false, accent: false },
  Contact: { w: 120, h: 5, size: 10, align: 'Left', bold: false, accent: false },
  Tax: { w: 80, h: 5, size: 10, align: 'Left', bold: false, accent: false },
  Branch: { w: 120, h: 5, size: 10, align: 'Left', bold: false, accent: false },
  Text: { w: 60, h: 6, size: 11, align: 'Left', bold: false, accent: false },
  Line: { w: 190, h: 1, size: 0, align: 'Left', bold: false, accent: true },
  Qr: { w: 18, h: 18, size: 0, align: 'Left', bold: false, accent: false },
};

const MAX_ELEMENTS = 24;
/** CSS px per mm on paper (96 dpi): font sizes are px on paper. */
const PAPER_PX_PER_MM = 96 / 25.4;
const snap = (v: number) => Math.round(v * 2) / 2;
const clamp = (v: number, min: number, max: number) => Math.min(Math.max(v, min), max);

interface Drag {
  mode: 'move' | 'resize';
  x: number;
  y: number;
  start: HeaderElement;
  group: HeaderElement[];
  recorded: boolean;
}

interface Marquee {
  x0: number;
  y0: number;
  additive: boolean;
  base: string[];
  moved: boolean;
}

/**
 * Print settings → Design → letterhead placed by hand (module 01d print designer). The letterhead at A4 width on a mm grid:
 * items are added from the palette, dragged (snapped to 0.5 mm) or moved with the arrow keys, and edited below. Ctrl + click
 * or a box drawn on empty space selects several; Ctrl + Z / Y undo and redo. The real letterhead shows in the preview.
 */
@Component({
  selector: 'app-letterhead-designer',
  imports: [NgIcon, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSwitchImports, HlmToggleGroupImports],
  providers: [
    provideIcons({
      lucideAlignCenter, lucideAlignLeft, lucideAlignRight, lucideBuilding2, lucideCopy, lucideGitBranch, lucideImage, lucideLanguages, lucideMapPin,
      lucideMinus, lucidePhone, lucideQrCode, lucideQuote, lucideReceipt, lucideRedo2, lucideTrash2, lucideType, lucideUndo2,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './letterhead-designer.html',
  // the Urdu name drawn in the same Nastaliq font the prints use (served from /fonts)
  styles: [`
    @font-face { font-family: 'Noto Nastaliq Urdu'; src: url('/fonts/NotoNastaliqUrdu.ttf') format('truetype'); font-display: swap; }
    .lh-ur { font-family: 'Noto Nastaliq Urdu', serif; line-height: 1.9; }
  `],
})
export class LetterheadDesigner {
  readonly design = input.required<PrintDesign>();
  readonly letterhead = input.required<LetterheadDraft>();
  readonly companyName = input('');
  readonly logo = input<string | null>(null);
  readonly changed = output<LetterheadLayout>();

  protected readonly kinds = Object.keys(ICONS) as HeaderElementKind[];
  protected readonly labels = ELEMENT_LABELS;
  protected readonly icons = ICONS;
  protected readonly canvasWidth = CANVAS_WIDTH;
  protected readonly maxElements = MAX_ELEMENTS;

  protected readonly elements = computed(() => this.design().elements);
  protected readonly height = computed(() => this.design().headerHeight);
  protected readonly selectedIds = signal<string[]>([]);
  protected readonly selectedId = signal<string | null>(null);
  protected readonly selected = computed(() => this.elements().find((e) => e.id === this.selectedId()) ?? null);
  protected readonly canUndo = signal(false);
  protected readonly canRedo = signal(false);
  protected readonly marqueeBox = signal<Box | null>(null);
  /** Screen px per mm: the canvas fills the card's width. */
  protected readonly k = signal(3);

  private readonly frame = viewChild<ElementRef<HTMLElement>>('frame');
  private readonly history = new DesignerHistory();
  private lastState: string | null = null;
  private drag: Drag | null = null;
  private marquee: Marquee | null = null;
  private lastKeyAt = 0;

  constructor() {
    // A layout that did not come from here (a ready design picked, changes discarded) starts the history over.
    effect(() => {
      const state = this.state(this.elements(), this.height());
      untracked(() => {
        if (state === this.lastState) return;
        this.history.reset(state);
        this.lastState = state;
        const ids = new Set(this.elements().map((e) => e.id));
        this.setSelection(this.selectedIds().filter((id) => ids.has(id)));
        this.refreshHistory();
      });
    });
    const observer = new ResizeObserver(([entry]) => this.k.set(Math.max(1, entry.contentRect.width / CANVAS_WIDTH)));
    effect(() => {
      const el = this.frame()?.nativeElement;
      if (el) observer.observe(el);
    });
    inject(DestroyRef).onDestroy(() => observer.disconnect());
  }

  // ---- what each element shows on the canvas ---------------------------------------------------------------------
  protected content(e: HeaderElement): { text: string; placeholder: boolean } {
    const l = this.letterhead();
    const join = (...parts: (string | null)[]) => parts.filter((p) => p && p.trim()).join(' · ');
    const value = (v: string | null | undefined, fallback: string) => (v && v.trim() ? { text: v, placeholder: false } : { text: fallback, placeholder: true });
    switch (e.kind) {
      case 'Name': return value(l.printName, this.companyName() || 'Company name');
      case 'NameUr': return value(l.nameUr, 'اردو نام');
      case 'Tagline': return value(l.tagline, 'Tagline');
      case 'Address': return value(l.address, 'Address');
      case 'Contact': return value(join(l.phone, l.email, l.website), 'Phone · email · website');
      case 'Tax': return value(join(l.ntn ? `NTN ${l.ntn}` : null, l.strn ? `STRN ${l.strn}` : null), 'NTN · STRN');
      case 'Branch': return { text: 'Branch: name · address (branch documents only)', placeholder: true };
      case 'Text': return value(e.text, 'Text');
      default: return { text: '', placeholder: false };
    }
  }

  /** Font size on screen for a size in px on paper. */
  protected fontPx(e: HeaderElement): number {
    return (e.size * this.k()) / PAPER_PX_PER_MM;
  }

  protected justify(align: ElementAlign): string {
    return align === 'Center' ? 'center' : align === 'Right' ? 'flex-end' : 'flex-start';
  }

  protected hasText(e: HeaderElement): boolean {
    return !['Logo', 'Line', 'Qr'].includes(e.kind);
  }

  // ---- changes -----------------------------------------------------------------------------------------------------
  private state(elements: HeaderElement[], headerHeight: number): string {
    return JSON.stringify({ elements, headerHeight });
  }

  private commit(elements: HeaderElement[], headerHeight = this.height(), merge = false): void {
    const state = this.state(elements, headerHeight);
    if (!this.history.record(state, merge)) return;
    this.lastState = state;
    this.changed.emit({ elements, headerHeight });
    this.refreshHistory();
  }

  private refreshHistory(): void {
    this.canUndo.set(this.history.canUndo);
    this.canRedo.set(this.history.canRedo);
  }

  protected undo(): void {
    this.restore(this.history.undo());
  }

  protected redo(): void {
    this.restore(this.history.redo());
  }

  private restore(state: string | null): void {
    if (!state) return;
    const layout = JSON.parse(state) as LetterheadLayout;
    this.lastState = state;
    this.changed.emit(layout);
    const ids = new Set(layout.elements.map((e) => e.id));
    this.setSelection(this.selectedIds().filter((id) => ids.has(id)));
    this.refreshHistory();
  }

  protected add(kind: HeaderElementKind): void {
    if (this.elements().length >= MAX_ELEMENTS) return;
    const base = NEW[kind];
    const H = this.height();
    const h = Math.min(base.h, H);
    const y = kind === 'Line' ? H - h : 0;
    const el: HeaderElement = { id: `${kind.toLowerCase()}-${Math.random().toString(36).slice(2, 6)}`, kind, x: 0, y, ...base, h, text: kind === 'Text' ? 'Your text' : null };
    this.commit([...this.elements(), el]);
    this.selectOnly(el.id);
  }

  protected patch(id: string, change: Partial<HeaderElement>, merge = false): void {
    const H = this.height();
    this.commit(this.elements().map((e) => {
      if (e.id !== id) return e;
      const n = { ...e, ...change };
      n.w = clamp(n.w, 1, CANVAS_WIDTH);
      n.h = clamp(n.h, 0.5, H);
      n.x = clamp(n.x, 0, CANVAS_WIDTH - n.w);
      n.y = clamp(n.y, 0, H - n.h);
      return n;
    }), H, merge);
  }

  protected setHeight(event: Event): void {
    const v = this.num(event);
    if (v === null) return;
    const H = clamp(snap(v), 15, 70);
    // items keep inside the new height: moved up, then shortened
    this.commit(this.elements().map((e) => {
      const h = Math.min(e.h, H);
      return { ...e, h, y: Math.min(e.y, H - h) };
    }), H);
  }

  protected removeSelected(): void {
    const ids = new Set(this.selectedIds());
    if (!ids.size) return;
    this.commit(this.elements().filter((e) => !ids.has(e.id)));
    this.selectOnly(null);
  }

  protected duplicateSelected(): void {
    const ids = new Set(this.selectedIds());
    const copies = this.elements().filter((e) => ids.has(e.id)).slice(0, MAX_ELEMENTS - this.elements().length)
      .map((e) => ({ ...e, id: `${e.kind.toLowerCase()}-${Math.random().toString(36).slice(2, 6)}`, x: Math.min(e.x + 2, CANVAS_WIDTH - e.w),
        y: Math.min(e.y + 2, this.height() - e.h) }));
    if (!copies.length) return;
    this.commit([...this.elements(), ...copies]);
    this.setSelection(copies.map((c) => c.id));
  }

  protected text(event: Event): string | null {
    const v = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    return v.trim() ? v : null;
  }

  protected num(event: Event): number | null {
    const v = Number((event.target as HTMLInputElement).value);
    return Number.isFinite(v) && (event.target as HTMLInputElement).value !== '' ? v : null;
  }

  protected setAlign(id: string, value: unknown): void {
    if (typeof value === 'string' && value) this.patch(id, { align: value as ElementAlign });
  }

  // ---- selection ---------------------------------------------------------------------------------------------------
  protected isSelected(id: string): boolean {
    return this.selectedIds().includes(id);
  }

  protected selectOnly(id: string | null): void {
    this.selectedIds.set(id ? [id] : []);
    this.selectedId.set(id);
  }

  private setSelection(ids: string[]): void {
    this.selectedIds.set(ids);
    if (!ids.includes(this.selectedId() ?? '')) this.selectedId.set(ids.at(-1) ?? null);
  }

  private toggle(id: string): void {
    const ids = this.selectedIds();
    if (ids.includes(id)) this.setSelection(ids.filter((x) => x !== id));
    else {
      this.selectedIds.set([...ids, id]);
      this.selectedId.set(id);
    }
  }

  protected layerClick(event: MouseEvent, id: string): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) this.toggle(id);
    else this.selectOnly(id);
  }

  // ---- canvas: drag, resize, select box, keys --------------------------------------------------------------------
  protected pointerDown(event: PointerEvent, el: HeaderElement, mode: 'move' | 'resize'): void {
    if (event.button !== 0) return;
    event.stopPropagation();
    event.preventDefault();
    if (mode === 'move' && (event.ctrlKey || event.metaKey || event.shiftKey)) {
      this.toggle(el.id);
      return;
    }
    if (mode === 'resize' || !this.isSelected(el.id)) this.selectOnly(el.id);
    else this.selectedId.set(el.id);
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    const ids = new Set(this.selectedIds());
    this.drag = { mode, x: event.clientX, y: event.clientY, start: el, group: this.elements().filter((e) => ids.has(e.id)), recorded: false };
  }

  protected canvasDown(event: PointerEvent, canvas: HTMLElement): void {
    if (event.button !== 0 || event.target !== canvas) return;
    const [x, y] = this.toMm(event, canvas);
    const additive = event.ctrlKey || event.metaKey || event.shiftKey;
    this.marquee = { x0: x, y0: y, additive, base: additive ? this.selectedIds() : [], moved: false };
    canvas.setPointerCapture(event.pointerId);
  }

  private toMm(event: PointerEvent, canvas: HTMLElement): [number, number] {
    const r = canvas.getBoundingClientRect();
    return [clamp((event.clientX - r.left) / this.k(), 0, CANVAS_WIDTH), clamp((event.clientY - r.top) / this.k(), 0, this.height())];
  }

  protected pointerMove(event: PointerEvent, canvas: HTMLElement): void {
    const m = this.marquee;
    if (m) {
      const [x, y] = this.toMm(event, canvas);
      const box = boxFrom(m.x0, m.y0, x, y);
      if (box.w < 0.5 && box.h < 0.5) return;
      m.moved = true;
      this.marqueeBox.set(box);
      this.setSelection([...new Set([...m.base, ...hitsInBox(this.elements(), box)])]);
      return;
    }
    const d = this.drag;
    if (!d) return;
    const dx = (event.clientX - d.x) / this.k();
    const dy = (event.clientY - d.y) / this.k();
    const H = this.height();
    if (d.mode === 'move') {
      const [cx, cy] = clampGroupMove(d.group, snap(dx), snap(dy), CANVAS_WIDTH, H);
      const moved = new Map(d.group.map((g) => [g.id, g]));
      this.commit(this.elements().map((e) => {
        const g = moved.get(e.id);
        return g ? { ...e, x: snap(g.x + cx), y: snap(g.y + cy) } : e;
      }), H, d.recorded);
    } else {
      const s = d.start;
      this.commit(this.elements().map((e) => e.id === s.id
        ? { ...e, w: clamp(snap(s.w + dx), 2, CANVAS_WIDTH - s.x), h: clamp(snap(s.h + dy), 0.5, H - s.y) }
        : e), H, d.recorded);
    }
    d.recorded = true;
  }

  protected pointerUp(): void {
    const m = this.marquee;
    if (m && !m.moved && !m.additive) this.selectOnly(null);
    this.marquee = null;
    this.marqueeBox.set(null);
    this.drag = null;
  }

  /** Arrows move the selection 0.5 mm (Shift: 5 mm); Alt + arrows resize the chosen item; Delete removes. */
  protected keydown(event: KeyboardEvent): void {
    const ctrl = event.ctrlKey || event.metaKey;
    const key = event.key.toLowerCase();
    if (ctrl && key === 'z') return this.handled(event, event.shiftKey ? () => this.redo() : () => this.undo());
    if (ctrl && key === 'y') return this.handled(event, () => this.redo());
    if (ctrl && key === 'a') return this.handled(event, () => this.setSelection(this.elements().map((e) => e.id)));
    if (ctrl && key === 'd') return this.handled(event, () => this.duplicateSelected());
    if (event.key === 'Escape') return this.handled(event, () => this.selectOnly(null));
    if (event.key === 'Delete' || event.key === 'Backspace') return this.handled(event, () => this.removeSelected());
    const step = event.shiftKey ? 5 : 0.5;
    const delta: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
    const move = delta[event.key];
    if (!move || !this.selectedIds().length) return;
    event.preventDefault();
    const now = Date.now();
    const merge = now - this.lastKeyAt < 600;
    this.lastKeyAt = now;
    const e = this.selected();
    if (event.altKey && e) {
      this.patch(e.id, { w: e.w + move[0], h: e.h + move[1] }, merge);
      return;
    }
    const ids = new Set(this.selectedIds());
    const group = this.elements().filter((x) => ids.has(x.id));
    const [cx, cy] = clampGroupMove(group, move[0], move[1], CANVAS_WIDTH, this.height());
    this.commit(this.elements().map((x) => (ids.has(x.id) ? { ...x, x: snap(x.x + cx), y: snap(x.y + cy) } : x)), this.height(), merge);
  }

  private handled(event: KeyboardEvent, action: () => void): void {
    event.preventDefault();
    action();
  }
}
