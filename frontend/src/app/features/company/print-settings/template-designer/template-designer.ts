import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, signal, untracked, viewChild } from '@angular/core';
import { DomSanitizer, SafeHtml, SafeResourceUrl } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideAlignCenter, lucideAlignCenterHorizontal, lucideAlignCenterVertical, lucideAlignEndHorizontal, lucideAlignEndVertical, lucideAlignHorizontalSpaceAround,
  lucideAlignJustify, lucideAlignLeft, lucideAlignRight, lucideAlignStartHorizontal, lucideAlignStartVertical, lucideAlignVerticalSpaceAround, lucideArrowDown,
  lucideArrowDownToLine, lucideArrowLeft, lucideArrowUp, lucideArrowUpToLine, lucideBarcode, lucideBold, lucideBraces, lucideBuilding2, lucideCalendar,
  lucideCaseSensitive, lucideCircle, lucideCopy, lucideDices, lucideEye, lucideEyeOff, lucideFileDigit, lucideFileDown, lucideGitBranch, lucideGripVertical,
  lucideGroup, lucideHash, lucideHeading, lucideImage, lucideImagePlus, lucideItalic, lucideLanguages, lucideLock, lucideLockOpen, lucideMagnet, lucideMapPin,
  lucideMaximize, lucideMinus, lucidePanelBottom, lucidePenLine, lucidePhone, lucidePilcrow, lucidePlus, lucideQrCode, lucideRedo2, lucideRotateCcw,
  lucideSeparatorHorizontal, lucideSquare, lucideSquareDashed, lucideTable, lucideTag, lucideTrash2, lucideType, lucideUnderline, lucideUngroup, lucideUndo2,
  lucideUpload, lucideUser, lucideX, lucideZoomIn, lucideZoomOut,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSeparatorImports } from '@spartan-ng/helm/separator';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { HlmToggleImports } from '@spartan-ng/helm/toggle';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { saveBlob } from '../../../../core/print/print.service';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { DesignerHistory } from '../../../products/pages/label-designer/designer-history';
import { ColorField } from './color-field';
import { PrintSettingsApi, PrintTemplate } from '../print-settings.api';
import {
  CanvasDocType, CanvasElement, CanvasField, CanvasMeta, CanvasPage, CanvasTemplate, CATEGORIES, contentHeight, contentWidth, DOC_LABELS, ElementStyle,
  FONTS, FORMATS, isThermal, LIBRARY, LibraryItem, MAX_ELEMENTS, MAX_IMAGE_CHARS, newId, normalize, PageFormat, pageOf, PX_PER_MM, SampleVariant,
  TableColumn, TableSettings, TYPE_ICONS, TYPE_LABELS, VARIANTS,
} from './canvas.model';
import {
  align, AlignTo, angleTo, bounds, clampMove, distribute, fitToPage, Guide, Handle, HANDLES, keepOnPage, Rect, resize, resizeColumns, rotatedBounds, snapEdge,
  snapMove, Spacing,
} from './canvas-geometry';

const ICONS = {
  lucideAlignCenter, lucideAlignCenterHorizontal, lucideAlignCenterVertical, lucideAlignEndHorizontal, lucideAlignEndVertical, lucideAlignHorizontalSpaceAround,
  lucideAlignJustify, lucideAlignLeft, lucideAlignRight, lucideAlignStartHorizontal, lucideAlignStartVertical, lucideAlignVerticalSpaceAround, lucideArrowDown,
  lucideArrowDownToLine, lucideArrowLeft, lucideArrowUp, lucideArrowUpToLine, lucideBarcode, lucideBold, lucideBraces, lucideBuilding2, lucideCalendar,
  lucideCaseSensitive, lucideCircle, lucideCopy, lucideDices, lucideEye, lucideEyeOff, lucideFileDigit, lucideFileDown, lucideGitBranch, lucideGripVertical,
  lucideGroup, lucideHash, lucideHeading, lucideImage, lucideImagePlus, lucideItalic, lucideLanguages, lucideLock, lucideLockOpen, lucideMagnet, lucideMapPin,
  lucideMaximize, lucideMinus, lucidePanelBottom, lucidePenLine, lucidePhone, lucidePilcrow, lucidePlus, lucideQrCode, lucideRedo2, lucideRotateCcw,
  lucideSeparatorHorizontal, lucideSquare, lucideSquareDashed, lucideTable, lucideTag, lucideTrash2, lucideType, lucideUnderline, lucideUngroup, lucideUndo2,
  lucideUpload, lucideUser, lucideX, lucideZoomIn, lucideZoomOut,
};

const CLIPBOARD_KEY = 'eas.print.canvas.clipboard';
const ZOOMS = [0.25, 0.33, 0.5, 0.67, 0.75, 0.9, 1, 1.25, 1.5, 2, 3];
const SNAP_PX = 6;
const r2 = (v: number) => Math.round(v * 100) / 100;

type Drag =
  | { kind: 'move'; x0: number; y0: number; start: Map<string, Rect>; moved: boolean }
  | { kind: 'resize'; id: string; handle: Handle; x0: number; y0: number; start: Rect; rotation: number }
  | { kind: 'rotate'; id: string; cx: number; cy: number }
  | { kind: 'marquee'; x0: number; y0: number; additive: boolean; base: string[] }
  | { kind: 'column'; id: string; index: number; x0: number; widths: number[] };

/** One row of the Layers list: top layer first. */
interface Layer {
  e: CanvasElement;
  index: number;
  label: string;
}

/**
 * Print settings → Templates → the document designer (module 01d). A free page like a drawing app: every text, label,
 * value, box, line, image, barcode, QR, table and signature is its own element, dragged, resized, turned, aligned with
 * smart guides, layered, grouped, locked and styled. Left: the elements library and the layers. Centre: the page, drawn by
 * the server on sample data (the same engine prints it), with the handles over it. Right: the chosen element's properties,
 * or the page. Preview shows the PDF exactly as it prints (a table grows, what is under it moves down, new pages repeat
 * its heading).
 */
@Component({
  selector: 'app-template-designer-page',
  imports: [
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSeparatorImports, HlmSkeletonImports, HlmSpinnerImports,
    HlmSwitchImports, HlmTabsImports, HlmTextareaImports, HlmToggleImports, HlmToggleGroupImports, HlmTooltipImports, FormErrorAlert, PageHeader, SelectImports, ColorField,
  ],
  providers: [provideIcons(ICONS)],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './template-designer.html',
  host: { '(document:keydown)': 'shortcut($event)', '(window:beforeunload)': 'beforeUnload($event)', class: 'flex flex-col gap-3' },
})
export class TemplateDesignerPage {
  private readonly api = inject(PrintSettingsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly confirm = inject(ConfirmService);
  private readonly sanitizer = inject(DomSanitizer);

  protected readonly categories = CATEGORIES;
  protected readonly formats = FORMATS;
  protected readonly variants = VARIANTS;
  protected readonly fonts = FONTS;
  protected readonly docLabels = DOC_LABELS;
  protected readonly docTypes: CanvasDocType[] = ['SaleInvoice', 'Voucher', 'Letterhead'];
  protected readonly typeLabels = TYPE_LABELS;
  protected readonly typeIcons = TYPE_ICONS;
  protected readonly handles = HANDLES;
  protected readonly px = PX_PER_MM;
  protected readonly Math = Math;
  protected readonly columnHint = '{{name}}';
  protected readonly fieldHint = '{{doc.number}}';
  protected readonly pageHint = '{page} and {pages}';
  protected readonly marginKeys = [
    { key: 'marginTop', label: 'Top' }, { key: 'marginRight', label: 'Right' }, { key: 'marginBottom', label: 'Bottom' }, { key: 'marginLeft', label: 'Left' },
  ] as const;
  protected readonly shortcuts = [
    { label: 'Undo / redo', keys: 'Ctrl+Z / Ctrl+Y' }, { label: 'Copy / cut / paste', keys: 'Ctrl+C / X / V' }, { label: 'Duplicate', keys: 'Ctrl+D' },
    { label: 'Select all', keys: 'Ctrl+A' }, { label: 'Several', keys: 'Ctrl+click / drag a box' }, { label: 'Group / ungroup', keys: 'Ctrl+G / Ctrl+Shift+G' },
    { label: 'Forward / backward', keys: 'Ctrl+] / Ctrl+[' }, { label: 'Lock', keys: 'Ctrl+L' }, { label: 'Move', keys: 'Arrows (Shift = 5 mm)' },
    { label: 'Place freely', keys: 'Hold Alt' }, { label: 'Straight move', keys: 'Hold Shift' }, { label: 'Zoom', keys: 'Ctrl+wheel / Ctrl+0' },
    { label: 'Save', keys: 'Ctrl+S' },
  ];

  private readonly id = this.route.snapshot.paramMap.get('id') ?? '';
  protected readonly template = signal<PrintTemplate | null>(null);
  protected readonly meta = signal<CanvasMeta | null>(null);
  protected readonly name = signal('');
  protected readonly design = signal<CanvasTemplate | null>(null);
  private readonly saved = signal('');

  protected readonly selection = signal<string[]>([]);
  protected readonly zoom = signal(1);
  protected readonly mode = signal<'edit' | 'preview'>('edit');
  protected readonly variant = signal<SampleVariant>('Normal');
  protected readonly seed = signal(1);
  protected readonly snapping = signal(true);
  protected readonly leftTab = signal<'elements' | 'layers'>('elements');

  protected readonly guides = signal<Guide[]>([]);
  protected readonly spacings = signal<Spacing[]>([]);
  protected readonly marquee = signal<Rect | null>(null);
  protected readonly dragging = signal(false);
  protected readonly renamingLayer = signal<string | null>(null);

  protected readonly error = signal<string | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly renderError = signal<string | null>(null);
  protected readonly rendering = signal(false);
  protected readonly pending = signal(false);
  protected readonly downloading = signal(false);
  protected readonly frameHtml = signal<SafeHtml | null>(null);
  private lastHtml: string | null = null;
  protected readonly pdfUrl = signal<SafeResourceUrl | null>(null);
  protected readonly pdfBusy = signal(false);

  private readonly history = new DesignerHistory(150);
  protected readonly canUndo = signal(false);
  protected readonly canRedo = signal(false);
  private lastKey: string | null = null;
  private lastAt = 0;
  private drag: Drag | null = null;
  private frameReady = false;
  private rawPdfUrl: string | null = null;
  private pasteCount = 0;
  private addCount = 0;

  private readonly stage = viewChild<ElementRef<HTMLElement>>('stage');
  private readonly scroller = viewChild<ElementRef<HTMLElement>>('scroller');
  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');
  private readonly textBox = viewChild<ElementRef<HTMLTextAreaElement>>('textBox');

  protected readonly dirty = computed(() => {
    const d = this.design();
    return !!d && this.snapshot(d, this.name()) !== this.saved();
  });
  protected readonly page = computed(() => this.design()?.page ?? null);
  protected readonly cw = computed(() => { const p = this.page(); return p ? contentWidth(p) : 0; });
  protected readonly ch = computed(() => { const p = this.page(); return p ? contentHeight(p) : 0; });
  protected readonly roll = computed(() => !!this.page() && isThermal(this.page()!.format));
  /** px per mm on screen. */
  protected readonly scale = computed(() => PX_PER_MM * this.zoom());
  protected readonly elements = computed(() => this.design()?.elements ?? []);
  protected readonly selected = computed(() => {
    const ids = new Set(this.selection());
    return this.elements().filter((e) => ids.has(e.id));
  });
  protected readonly single = computed(() => (this.selected().length === 1 ? this.selected()[0] : null));
  protected readonly selectionBox = computed(() => (this.selected().length > 1 ? bounds(this.selected().map(rotatedBounds)) : null));
  protected readonly layers = computed<Layer[]>(() =>
    this.elements().map((e, index) => ({ e, index, label: this.labelOf(e) })).reverse());
  protected readonly fields = computed<CanvasField[]>(() => {
    const d = this.design();
    return d ? (this.meta()?.fields[d.doc] ?? []).filter((f) => !f.list) : [];
  });
  protected readonly lists = computed(() => {
    const d = this.design();
    return d ? (this.meta()?.lists[d.doc] ?? []) : [];
  });
  protected readonly library = computed(() => {
    const doc = this.design()?.doc ?? 'SaleInvoice';
    return CATEGORIES.map((c) => ({ category: c, items: LIBRARY.filter((i) => i.category === c && (!i.docs || i.docs.includes(doc))) }));
  });
  protected readonly zoomLabel = computed(() => `${Math.round(this.zoom() * 100)}%`);
  /** Column boundaries of the chosen table, in mm from its left edge. */
  protected readonly columnStops = computed(() => {
    const e = this.single();
    if (!e?.table || e.rotation) return [];
    const total = e.table.columns.reduce((s, c) => s + c.width, 0) || 1;
    let at = 0;
    return e.table.columns.slice(0, -1).map((c) => (at += (c.width / total) * e.w));
  });

  constructor() {
    void this.load();
    const destroy = inject(DestroyRef);
    // the page to edit on: drawn by the server a moment after the last change (not while dragging: the frame is patched live)
    let timer: ReturnType<typeof setTimeout> | undefined;
    let asked = 0;
    destroy.onDestroy(() => {
      clearTimeout(timer);
      clearTimeout(pdfTimer);
      if (this.rawPdfUrl) URL.revokeObjectURL(this.rawPdfUrl);
    });
    effect(() => {
      const design = this.design();
      const variant = this.variant();
      const seed = this.seed();
      if (!design || this.dragging()) return;
      clearTimeout(timer);
      timer = setTimeout(() => untracked(async () => {
        const ask = ++asked;
        this.rendering.set(true);
        try {
          const { html } = await firstValueFrom(this.api.render({ design, variant, seed, mode: 'Edit' }));
          if (ask !== asked) return;
          this.showHtml(html);
          this.renderError.set(null);
        } catch (error) {
          if (ask === asked) this.renderError.set(problemMessage(error));
        } finally {
          if (ask === asked) this.rendering.set(false);
        }
      }), 180);
    });
    // Preview: the PDF as it prints
    let pdfTimer: ReturnType<typeof setTimeout> | undefined;
    let pdfAsked = 0;
    effect(() => {
      const design = this.design();
      const variant = this.variant();
      const seed = this.seed();
      if (!design || this.mode() !== 'preview') return;
      clearTimeout(pdfTimer);
      pdfTimer = setTimeout(() => untracked(async () => {
        const ask = ++pdfAsked;
        this.pdfBusy.set(true);
        try {
          const blob = await firstValueFrom(this.api.renderPdf({ design, variant, seed, mode: 'Print' }));
          if (ask !== pdfAsked) return;
          if (this.rawPdfUrl) URL.revokeObjectURL(this.rawPdfUrl);
          this.rawPdfUrl = URL.createObjectURL(blob);
          this.pdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.rawPdfUrl + '#toolbar=1&view=FitH'));
          this.renderError.set(null);
        } catch (error) {
          if (ask === pdfAsked) {
            this.renderError.set(problemMessage(error));
            toastError(error);
          }
        } finally {
          if (ask === pdfAsked) this.pdfBusy.set(false);
        }
      }), 250);
    });
  }

  // ---------------------------------------------------------------- state and history

  private snapshot(d: CanvasTemplate, name: string): string {
    return JSON.stringify({ name, d });
  }

  /**
   * A change to the design. Changes with the same `key` close together (typing in one box, dragging a colour, a run of
   * arrow-key nudges) are one step to undo.
   */
  protected apply(next: CanvasTemplate, key: string | null = null): void {
    const now = Date.now();
    const merge = key !== null && key === this.lastKey && now - this.lastAt < 1500;
    this.lastKey = key;
    this.lastAt = now;
    this.design.set(next);
    if (this.history.record(this.snapshot(next, this.name()), merge)) this.syncHistory();
  }

  private syncHistory(): void {
    this.canUndo.set(this.history.canUndo);
    this.canRedo.set(this.history.canRedo);
  }

  private restore(state: string | null): void {
    if (!state) return;
    const { name, d } = JSON.parse(state) as { name: string; d: CanvasTemplate };
    this.name.set(name);
    this.design.set(d);
    const ids = new Set(d.elements.map((e) => e.id));
    this.selection.update((s) => s.filter((id) => ids.has(id)));
    this.lastKey = null;
    this.syncHistory();
  }

  protected undo(): void {
    this.restore(this.history.undo());
  }

  protected redo(): void {
    this.restore(this.history.redo());
  }

  protected setName(value: string): void {
    this.name.set(value);
    const d = this.design();
    if (d && this.history.record(this.snapshot(d, value), this.lastKey === 'name')) this.syncHistory();
    this.lastKey = 'name';
  }

  /** Changes elements by id; `f` returns the new element. */
  private patchElements(ids: Iterable<string>, f: (e: CanvasElement) => CanvasElement, key: string | null = null): void {
    const d = this.design();
    if (!d) return;
    const set = new Set(ids);
    this.apply({ ...d, elements: d.elements.map((e) => (set.has(e.id) ? f(e) : e)) }, key);
  }

  protected patch(id: string, changes: Partial<CanvasElement>, key: string | null = null): void {
    this.patchElements([id], (e) => ({ ...e, ...changes }), key);
  }

  protected setStyle<K extends keyof ElementStyle>(id: string, k: K, value: ElementStyle[K], merge = false): void {
    this.patchElements([id], (e) => ({ ...e, style: { ...e.style, [k]: value } }), merge ? `style:${id}:${k}` : null);
  }

  protected setTable<K extends keyof TableSettings>(id: string, k: K, value: TableSettings[K], merge = false): void {
    this.patchElements([id], (e) => (e.table ? { ...e, table: { ...e.table, [k]: value } } : e), merge ? `table:${id}:${k}` : null);
  }

  protected setCode<K extends keyof NonNullable<CanvasElement['code']>>(id: string, k: K, value: NonNullable<CanvasElement['code']>[K], merge = false): void {
    this.patchElements([id], (e) => ({ ...e, code: { ...(e.code ?? { format: 'Code128', showText: true, level: 'M', foreground: '#000000', background: '#FFFFFF' }), [k]: value } }),
      merge ? `code:${id}:${k}` : null);
  }

  // ---------------------------------------------------------------- loading and saving

  private async load(): Promise<void> {
    try {
      const [template, meta] = await Promise.all([firstValueFrom(this.api.template(this.id)), firstValueFrom(this.api.meta())]);
      const design = normalize(template.design);
      this.template.set(template);
      this.meta.set(meta);
      this.name.set(template.name);
      this.design.set(design);
      this.saved.set(this.snapshot(design, template.name));
      this.history.reset(this.saved());
      this.syncHistory();
      setTimeout(() => this.fit());
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  protected async save(): Promise<void> {
    const d = this.design();
    const name = this.name().trim();
    if (!d || this.pending() || !this.dirty()) return;
    if (!name) {
      toast.error('Give the template a name');
      return;
    }
    this.pending.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.saveTemplate(this.id, { name, design: d }));
      const design = normalize(saved.design);
      this.template.set(saved);
      this.name.set(saved.name);
      this.design.set(design);
      this.saved.set(this.snapshot(design, saved.name));
      this.history.rebase(this.saved());
      toast.success(`Template "${saved.name}" saved`);
    } catch (error) {
      this.error.set(problemMessage(error));
      toastError(error);
    } finally {
      this.pending.set(false);
    }
  }

  protected async discard(): Promise<void> {
    const ok = await this.confirm.ask({ title: 'Discard your changes?', description: 'The template goes back to how it was last saved.', confirmLabel: 'Discard', destructive: true });
    if (!ok) return;
    this.restore(this.saved());
    this.history.reset(this.saved());
    this.syncHistory();
    toast('Changes discarded');
  }

  /** Back to the ready design it started from, on the same page. */
  protected async reset(): Promise<void> {
    const d = this.design();
    if (!d) return;
    const starter = this.meta()?.starters.find((s) => s.key === d.starter)?.label ?? d.starter;
    const ok = await this.confirm.ask({
      title: `Reset to "${starter}"?`, description: 'Every element goes back to the ready design. You can undo this until you leave the page.', confirmLabel: 'Reset', destructive: true,
    });
    if (!ok) return;
    try {
      const fresh = normalize(await firstValueFrom(this.api.starter(d.starter, d.page, d.doc)));
      this.selection.set([]);
      this.apply(fresh);
      toast.success('Template reset', { description: `Back to the ${starter} design.` });
    } catch (error) {
      toastError(error);
    }
  }

  protected async samplePdf(): Promise<void> {
    const d = this.design();
    if (!d) return;
    this.downloading.set(true);
    try {
      saveBlob(await firstValueFrom(this.api.renderPdf({ design: d, variant: this.variant(), seed: this.seed(), mode: 'Print' })), `${this.fileName()}.pdf`);
      toast.success('Sample PDF downloaded');
    } catch (error) {
      toastError(error);
    } finally {
      this.downloading.set(false);
    }
  }

  private fileName(): string {
    return (this.name().trim() || 'template').replace(/[^\w\- ]+/g, '').replace(/\s+/g, '-').toLowerCase();
  }

  protected beforeUnload(event: BeforeUnloadEvent): void {
    if (this.dirty()) event.preventDefault();
  }

  // ---------------------------------------------------------------- the frame (server-drawn page)

  /** Puts the server's page in the frame: the first time as a new document, then in place so it does not flash. */
  private showHtml(html: string): void {
    this.lastHtml = html;
    const doc = this.frame()?.nativeElement.contentDocument;
    if (!this.frameReady || !doc?.body) {
      this.frameHtml.set(this.sanitizer.bypassSecurityTrustHtml(html));
      return;
    }
    const parsed = new DOMParser().parseFromString(html, 'text/html');
    doc.head.innerHTML = parsed.head.innerHTML;
    doc.body.className = parsed.body.className;
    doc.body.innerHTML = parsed.body.innerHTML;
  }

  protected frameLoaded(): void {
    this.frameReady = !!this.frame()?.nativeElement.contentDocument?.body?.children.length;
  }

  /** While dragging, the drawn elements follow the handles at once. */
  private patchFrame(ids: Iterable<string>): void {
    const doc = this.frame()?.nativeElement.contentDocument;
    if (!doc) return;
    const byId = new Map(this.elements().map((e) => [e.id, e]));
    for (const id of ids) {
      const e = byId.get(id);
      const node = doc.querySelector<HTMLElement>(`[data-id="${CSS.escape(id)}"]`);
      if (!e || !node) continue;
      node.style.left = `${e.x}mm`;
      node.style.top = `${e.y}mm`;
      node.style.width = `${e.w}mm`;
      node.style.height = `${e.h}mm`;
      node.style.transform = e.rotation ? `rotate(${e.rotation}deg)` : '';
    }
  }

  // ---------------------------------------------------------------- zoom

  protected setZoom(z: number): void {
    this.zoom.set(Math.min(3, Math.max(0.25, r2(z))));
  }

  protected zoomStep(dir: 1 | -1): void {
    const z = this.zoom();
    const next = dir > 0 ? ZOOMS.find((v) => v > z + 0.001) : [...ZOOMS].reverse().find((v) => v < z - 0.001);
    this.setZoom(next ?? z);
  }

  /** The whole page width in view (a sheet), or a roll at a comfortable size. */
  protected fit(): void {
    const p = this.page();
    const box = this.scroller()?.nativeElement;
    if (!p || !box) return;
    const byWidth = (box.clientWidth - 48) / (p.width * PX_PER_MM);
    const byHeight = (box.clientHeight - 48) / (p.height * PX_PER_MM);
    this.setZoom(isThermal(p.format) ? Math.min(2, byWidth, Math.max(byHeight, 1)) : Math.min(byWidth, Math.max(byHeight, byWidth * 0.6), 2));
  }

  protected wheel(event: WheelEvent): void {
    if (!event.ctrlKey) return;
    event.preventDefault();
    this.zoomStep(event.deltaY < 0 ? 1 : -1);
  }

  // ---------------------------------------------------------------- pointer on the page

  /** The pointer in mm from the top-left of the printable area. */
  private toMm(event: { clientX: number; clientY: number }): { x: number; y: number } {
    const stage = this.stage()?.nativeElement;
    const p = this.page();
    if (!stage || !p) return { x: 0, y: 0 };
    const r = stage.getBoundingClientRect();
    const k = this.scale();
    return { x: (event.clientX - r.left) / k - p.marginLeft, y: (event.clientY - r.top) / k - p.marginTop };
  }

  private tolerance(event: PointerEvent): number {
    return this.snapping() && !event.altKey ? SNAP_PX / this.scale() : 0;
  }

  /** Ids that go together: an element's group. */
  private withGroups(ids: string[]): string[] {
    const groups = new Set(this.elements().filter((e) => ids.includes(e.id) && e.group).map((e) => e.group));
    return this.elements().filter((e) => ids.includes(e.id) || (e.group && groups.has(e.group))).map((e) => e.id);
  }

  protected elementDown(event: PointerEvent, e: CanvasElement): void {
    if (event.button !== 0 || this.mode() !== 'edit') return;
    event.stopPropagation();
    const toggle = event.ctrlKey || event.metaKey || event.shiftKey;
    const ids = this.withGroups([e.id]);
    if (toggle) {
      const has = this.selection().includes(e.id);
      this.selection.update((s) => (has ? s.filter((x) => !ids.includes(x)) : [...new Set([...s, ...ids])]));
      return;
    }
    if (!this.selection().includes(e.id)) this.selection.set(ids);
    const movable = this.selected().filter((x) => !x.locked);
    if (!movable.length) return;
    const p = this.toMm(event);
    this.begin(event, { kind: 'move', x0: p.x, y0: p.y, start: new Map(movable.map((x) => [x.id, { x: x.x, y: x.y, w: x.w, h: x.h }])), moved: false });
  }

  protected backgroundDown(event: PointerEvent): void {
    if (event.button !== 0 || this.mode() !== 'edit') return;
    const p = this.toMm(event);
    const additive = event.ctrlKey || event.metaKey || event.shiftKey;
    if (!additive) this.selection.set([]);
    this.begin(event, { kind: 'marquee', x0: p.x, y0: p.y, additive, base: additive ? this.selection() : [] });
  }

  protected handleDown(event: PointerEvent, e: CanvasElement, handle: Handle): void {
    event.stopPropagation();
    if (event.button !== 0 || e.locked) return;
    const p = this.toMm(event);
    this.begin(event, { kind: 'resize', id: e.id, handle, x0: p.x, y0: p.y, start: { x: e.x, y: e.y, w: e.w, h: e.h }, rotation: e.rotation });
  }

  protected rotateDown(event: PointerEvent, e: CanvasElement): void {
    event.stopPropagation();
    if (event.button !== 0 || e.locked) return;
    this.begin(event, { kind: 'rotate', id: e.id, cx: e.x + e.w / 2, cy: e.y + e.h / 2 });
  }

  protected columnDown(event: PointerEvent, e: CanvasElement, index: number): void {
    event.stopPropagation();
    if (event.button !== 0 || e.locked || !e.table) return;
    const p = this.toMm(event);
    this.begin(event, { kind: 'column', id: e.id, index, x0: p.x, widths: e.table.columns.map((c) => c.width) });
  }

  private begin(event: PointerEvent, drag: Drag): void {
    this.drag = drag;
    this.lastKey = null;
    (event.currentTarget as HTMLElement | null)?.setPointerCapture?.(event.pointerId);
    this.stage()?.nativeElement.setPointerCapture?.(event.pointerId);
    if (drag.kind !== 'marquee') this.dragging.set(true);
  }

  protected pointerMove(event: PointerEvent): void {
    const drag = this.drag;
    const d = this.design();
    if (!drag || !d) return;
    const p = this.toMm(event);
    const W = this.cw();
    const H = this.roll() ? null : this.ch();
    const key = `drag:${drag.kind}`;
    if (drag.kind === 'marquee') {
      const box = { x: Math.min(drag.x0, p.x), y: Math.min(drag.y0, p.y), w: Math.abs(p.x - drag.x0), h: Math.abs(p.y - drag.y0) };
      this.marquee.set(box);
      const hits = this.elements().filter((e) => !e.hidden).filter((e) => {
        const b = rotatedBounds(e);
        return b.x <= box.x + box.w && b.x + b.w >= box.x && b.y <= box.y + box.h && b.y + b.h >= box.y;
      }).map((e) => e.id);
      this.selection.set([...new Set([...drag.base, ...this.withGroups(hits)])]);
      return;
    }
    if (drag.kind === 'move') {
      let dx = p.x - drag.x0;
      let dy = p.y - drag.y0;
      if (!drag.moved && Math.hypot(dx, dy) * this.scale() < 3) return;
      drag.moved = true;
      if (event.shiftKey) (Math.abs(dx) > Math.abs(dy) ? (dy = 0) : (dx = 0));
      const start = [...drag.start.values()];
      const box = bounds(start.map((r) => ({ ...r, x: r.x + dx, y: r.y + dy })));
      const tol = this.tolerance(event);
      const others = this.elements().filter((e) => !e.hidden && !drag.start.has(e.id)).map(rotatedBounds);
      const snap = tol ? snapMove(box, others, W, H ?? this.ch(), tol) : { dx: 0, dy: 0, guides: [], spacings: [] };
      [dx, dy] = clampMove(start, dx + snap.dx, dy + snap.dy, W, H);
      this.guides.set(snap.guides);
      this.spacings.set(snap.spacings);
      this.apply({ ...d, elements: d.elements.map((e) => { const s = drag.start.get(e.id); return s ? { ...e, x: r2(s.x + dx), y: r2(s.y + dy) } : e; }) }, key);
      this.patchFrame(drag.start.keys());
      return;
    }
    if (drag.kind === 'resize') {
      const e = d.elements.find((x) => x.id === drag.id);
      if (!e) return;
      let next = resize(drag.start, drag.rotation, drag.handle, p.x - drag.x0, p.y - drag.y0, event.shiftKey, e.type === 'Line' ? 0.5 : 2);
      const guides: Guide[] = [];
      const tol = this.tolerance(event);
      if (tol && !drag.rotation) {
        const others = this.elements().filter((x) => !x.hidden && x.id !== e.id).map(rotatedBounds);
        if (drag.handle.sx) {
          const edge = drag.handle.sx > 0 ? next.x + next.w : next.x;
          const s = snapEdge(edge, 'x', others, W, this.ch(), tol);
          if (s.guide) {
            next = drag.handle.sx > 0 ? { ...next, w: r2(s.value - next.x) } : { ...next, x: r2(s.value), w: r2(next.x + next.w - s.value) };
            guides.push(s.guide);
          }
        }
        if (drag.handle.sy) {
          const edge = drag.handle.sy > 0 ? next.y + next.h : next.y;
          const s = snapEdge(edge, 'y', others, W, this.ch(), tol);
          if (s.guide) {
            next = drag.handle.sy > 0 ? { ...next, h: r2(s.value - next.y) } : { ...next, y: r2(s.value), h: r2(next.y + next.h - s.value) };
            guides.push(s.guide);
          }
        }
      }
      if (!drag.rotation) next = keepOnPage(next, W, H);
      if (next.w < 0.5 || next.h < 0.5) return;
      this.guides.set(guides);
      this.patchElements([e.id], (x) => ({ ...x, ...next }), key);
      this.patchFrame([e.id]);
      return;
    }
    if (drag.kind === 'rotate') {
      const rotation = angleTo(drag.cx, drag.cy, p.x, p.y, event.shiftKey);
      this.patchElements([drag.id], (x) => ({ ...x, rotation }), key);
      this.patchFrame([drag.id]);
      return;
    }
    if (drag.kind === 'column') {
      const e = d.elements.find((x) => x.id === drag.id);
      if (!e?.table) return;
      const widths = resizeColumns(drag.widths, e.w, drag.index, p.x - drag.x0);
      this.patchElements([e.id], (x) => ({ ...x, table: { ...x.table!, columns: x.table!.columns.map((c, i) => ({ ...c, width: widths[i] })) } }), key);
    }
  }

  protected pointerUp(): void {
    if (!this.drag) return;
    this.drag = null;
    this.lastKey = null;
    this.marquee.set(null);
    this.guides.set([]);
    this.spacings.set([]);
    this.dragging.set(false);
  }

  protected doubleClick(e: CanvasElement): void {
    if (['Text', 'Signature', 'PageNumber', 'Barcode', 'Qr'].includes(e.type)) {
      this.selection.set([e.id]);
      setTimeout(() => this.textBox()?.nativeElement.focus());
    }
  }

  // ---------------------------------------------------------------- adding elements

  /** Adds an element from the library: where it was dropped, else near the top-left, stepping so new ones do not stack. */
  protected add(item: LibraryItem, at?: { x: number; y: number }): void {
    const d = this.design();
    if (!d) return;
    if (d.elements.length >= MAX_ELEMENTS) {
      toast.error(`A template holds at most ${MAX_ELEMENTS} elements`);
      return;
    }
    const made = item.make(d.doc);
    const W = this.cw();
    const w = Math.min(made.w, W);
    const h = this.roll() ? made.h : Math.min(made.h, this.ch());
    const step = (this.addCount++ % 8) * 4;
    const x = at ? at.x - w / 2 : Math.min(W - w, 10 + step);
    const y = at ? at.y - h / 2 : Math.min(this.ch() - h, 10 + step);
    const box = keepOnPage({ x, y, w, h }, W, this.roll() ? null : this.ch());
    const id = newId(item.key, d.elements.map((e) => e.id));
    this.apply({ ...d, elements: [...d.elements, { ...made, ...box, id }] });
    this.selection.set([id]);
    toast.success(`${item.label} added`);
  }

  protected libraryDrag(event: DragEvent, item: LibraryItem): void {
    event.dataTransfer?.setData('text/x-canvas-item', item.key);
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'copy';
  }

  protected stageDragOver(event: DragEvent): void {
    if (event.dataTransfer?.types.includes('text/x-canvas-item')) {
      event.preventDefault();
      event.dataTransfer.dropEffect = 'copy';
    }
  }

  protected stageDrop(event: DragEvent): void {
    const key = event.dataTransfer?.getData('text/x-canvas-item');
    const item = LIBRARY.find((i) => i.key === key);
    if (!item) return;
    event.preventDefault();
    this.add(item, this.toMm(event));
  }

  // ---------------------------------------------------------------- selection actions

  protected selectAll(): void {
    this.selection.set(this.elements().filter((e) => !e.hidden).map((e) => e.id));
  }

  protected removeSelected(): void {
    const d = this.design();
    const ids = new Set(this.selected().filter((e) => !e.locked).map((e) => e.id));
    if (!d || !ids.size) {
      if (this.selected().length) toast.error('Locked elements are not deleted', { description: 'Unlock them first.' });
      return;
    }
    this.apply({ ...d, elements: d.elements.filter((e) => !ids.has(e.id)) });
    this.selection.set([]);
    toast(`${ids.size === 1 ? 'Element' : ids.size + ' elements'} deleted`, { action: { label: 'Undo', onClick: () => this.undo() } });
  }

  /** Copies with fresh ids, a little lower and to the right; groups stay groups (under new names). */
  private clones(list: CanvasElement[], offset: number): CanvasElement[] {
    const d = this.design();
    if (!d) return [];
    const taken = d.elements.map((e) => e.id);
    const groups = new Map<string, string>();
    return list.map((e) => {
      const id = newId(e.type, taken);
      taken.push(id);
      const group = e.group ? (groups.get(e.group) ?? groups.set(e.group, newId('g', [...groups.values(), ...d.elements.map((x) => x.group ?? '')])).get(e.group)!) : null;
      const box = keepOnPage({ x: e.x + offset, y: e.y + offset, w: e.w, h: e.h }, this.cw(), this.roll() ? null : this.ch());
      return { ...structuredClone(e), id, group, locked: false, ...box };
    });
  }

  protected duplicateSelected(): void {
    const d = this.design();
    const list = this.selected();
    if (!d || !list.length) return;
    if (d.elements.length + list.length > MAX_ELEMENTS) {
      toast.error(`A template holds at most ${MAX_ELEMENTS} elements`);
      return;
    }
    const copies = this.clones(list, 4);
    this.apply({ ...d, elements: [...d.elements, ...copies] });
    this.selection.set(copies.map((e) => e.id));
    toast.success(copies.length === 1 ? 'Element duplicated' : `${copies.length} elements duplicated`);
  }

  protected copySelected(cut = false): void {
    const list = this.selected();
    if (!list.length) return;
    try {
      localStorage.setItem(CLIPBOARD_KEY, JSON.stringify(list));
    } catch {
      toast.error('Could not copy', { description: 'The browser refused to keep it (too big).' });
      return;
    }
    this.pasteCount = 0;
    if (cut) {
      this.removeSelected();
      toast(`${list.length === 1 ? 'Element' : list.length + ' elements'} cut`);
    } else toast(`${list.length === 1 ? 'Element' : list.length + ' elements'} copied`, { description: 'Paste with Ctrl+V, also in another template.' });
  }

  protected paste(): void {
    const d = this.design();
    let list: CanvasElement[] = [];
    try {
      list = JSON.parse(localStorage.getItem(CLIPBOARD_KEY) ?? '[]') as CanvasElement[];
    } catch {
      list = [];
    }
    if (!d || !Array.isArray(list) || !list.length) return;
    if (d.elements.length + list.length > MAX_ELEMENTS) {
      toast.error(`A template holds at most ${MAX_ELEMENTS} elements`);
      return;
    }
    const copies = this.clones(normalize({ ...d, elements: list }).elements, 4 * ++this.pasteCount);
    this.apply({ ...d, elements: [...d.elements, ...copies] });
    this.selection.set(copies.map((e) => e.id));
    toast.success(copies.length === 1 ? 'Element pasted' : `${copies.length} elements pasted`);
  }

  protected group(): void {
    const list = this.selected();
    const d = this.design();
    if (!d || list.length < 2) return;
    const g = newId('g', d.elements.map((e) => e.group ?? ''));
    this.patchElements(list.map((e) => e.id), (e) => ({ ...e, group: g }));
    toast.success(`${list.length} elements grouped`, { description: 'They are chosen and moved together.' });
  }

  protected ungroup(): void {
    const list = this.selected().filter((e) => e.group);
    if (!list.length) return;
    this.patchElements(list.map((e) => e.id), (e) => ({ ...e, group: null }));
    toast.success('Group taken apart');
  }

  protected readonly canGroup = computed(() => {
    const list = this.selected();
    return list.length > 1 && !list.every((e) => e.group && e.group === list[0].group);
  });
  protected readonly canUngroup = computed(() => this.selected().some((e) => e.group));

  protected toggleLock(): void {
    const list = this.selected();
    if (!list.length) return;
    const lock = list.some((e) => !e.locked);
    this.patchElements(list.map((e) => e.id), (e) => ({ ...e, locked: lock }));
    toast(lock ? 'Locked: it no longer moves or resizes' : 'Unlocked');
  }

  protected toggleHidden(e: CanvasElement): void {
    this.patch(e.id, { hidden: !e.hidden });
    if (!e.hidden) this.selection.update((s) => s.filter((x) => x !== e.id));
  }

  /** Layer order: forward / backward one step, or to the front / back. */
  protected arrange(where: 'forward' | 'backward' | 'front' | 'back'): void {
    const d = this.design();
    const ids = new Set(this.selection());
    if (!d || !ids.size) return;
    let list = [...d.elements];
    const chosen = list.filter((e) => ids.has(e.id));
    const rest = list.filter((e) => !ids.has(e.id));
    if (where === 'front') list = [...rest, ...chosen];
    else if (where === 'back') list = [...chosen, ...rest];
    else if (where === 'forward') {
      for (let i = list.length - 2; i >= 0; i--) if (ids.has(list[i].id) && !ids.has(list[i + 1].id)) [list[i], list[i + 1]] = [list[i + 1], list[i]];
    } else {
      for (let i = 1; i < list.length; i++) if (ids.has(list[i].id) && !ids.has(list[i - 1].id)) [list[i], list[i - 1]] = [list[i - 1], list[i]];
    }
    this.apply({ ...d, elements: list });
  }

  protected alignSelected(to: AlignTo): void {
    const list = this.selected().filter((e) => !e.locked);
    if (!list.length) return;
    const moves = align(list, to, this.cw(), this.ch());
    this.patchElements(moves.keys(), (e) => ({ ...e, ...moves.get(e.id)! }));
  }

  protected distributeSelected(axis: 'x' | 'y'): void {
    const moves = distribute(this.selected().filter((e) => !e.locked), axis);
    if (!moves.size) return;
    this.patchElements(moves.keys(), (e) => ({ ...e, ...moves.get(e.id)! }));
  }

  private nudge(dx: number, dy: number): void {
    const list = this.selected().filter((e) => !e.locked);
    if (!list.length) return;
    [dx, dy] = clampMove(list, dx, dy, this.cw(), this.roll() ? null : this.ch());
    this.patchElements(list.map((e) => e.id), (e) => ({ ...e, x: r2(e.x + dx), y: r2(e.y + dy) }), 'nudge');
  }

  // ---------------------------------------------------------------- layers

  protected layerClick(event: MouseEvent, e: CanvasElement): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) this.selection.update((s) => (s.includes(e.id) ? s.filter((x) => x !== e.id) : [...s, e.id]));
    else this.selection.set([e.id]);
  }

  protected layerDrag(event: DragEvent, index: number): void {
    event.dataTransfer?.setData('text/x-canvas-layer', String(index));
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'move';
  }

  protected layerOver(event: DragEvent): void {
    if (event.dataTransfer?.types.includes('text/x-canvas-layer')) event.preventDefault();
  }

  /** Drops a layer onto another row: it takes that row's place in the order. */
  protected layerDrop(event: DragEvent, target: number): void {
    const from = Number(event.dataTransfer?.getData('text/x-canvas-layer'));
    const d = this.design();
    if (!d || Number.isNaN(from) || from === target) return;
    event.preventDefault();
    const list = [...d.elements];
    const [moved] = list.splice(from, 1);
    list.splice(target, 0, moved);
    this.apply({ ...d, elements: list });
  }

  protected renameLayer(e: CanvasElement, value: string): void {
    this.patch(e.id, { name: value.trim() ? value.trim().slice(0, 60) : null });
    this.renamingLayer.set(null);
  }

  protected labelOf(e: CanvasElement): string {
    if (e.name) return e.name;
    if ((e.type === 'Text' || e.type === 'Signature') && e.text) return e.text.replace(/\s+/g, ' ').slice(0, 40);
    if (e.type === 'Image') return e.image?.src === 'logo' ? 'Logo' : 'Image';
    return TYPE_LABELS[e.type];
  }

  // ---------------------------------------------------------------- properties

  protected num(event: Event): number {
    const v = Number((event.target as HTMLInputElement).value);
    return Number.isFinite(v) ? v : 0;
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement | HTMLTextAreaElement).value;
  }

  /** X / Y / W / H / turn typed in: kept on the page. */
  protected setBox(e: CanvasElement, k: 'x' | 'y' | 'w' | 'h' | 'rotation', value: number): void {
    if (k === 'rotation') {
      this.patch(e.id, { rotation: Math.max(-180, Math.min(180, r2(value))) });
      return;
    }
    const min = e.type === 'Line' ? 0.5 : 1;
    const next = { x: e.x, y: e.y, w: e.w, h: e.h, [k]: k === 'w' || k === 'h' ? Math.max(min, value) : value };
    this.patch(e.id, keepOnPage(next, this.cw(), this.roll() ? null : this.ch()));
  }

  protected readonly starterLabel = computed(() => {
    const key = this.design()?.starter;
    return this.meta()?.starters.find((s) => s.key === key)?.label ?? key ?? '';
  });

  protected setImageFit(e: CanvasElement, fit: NonNullable<CanvasElement['image']>['fit']): void {
    this.patch(e.id, { image: { src: e.image?.src ?? null, fit } });
  }

  protected setColumnFormat(e: CanvasElement, index: number, format: TableColumn['format']): void {
    this.setColumn(e, index, { format, align: format === 'Text' ? e.table!.columns[index].align : 'Right' });
  }

  protected setColumnAlign(e: CanvasElement, index: number, align: TableColumn['align']): void {
    this.setColumn(e, index, { align });
  }

  protected pick<T>(value: unknown, apply: (v: T) => void): void {
    if (value !== null && value !== undefined && value !== '') apply(value as T);
  }

  protected insertField(e: CanvasElement, key: unknown): void {
    if (typeof key !== 'string' || !key) return;
    const box = this.textBox()?.nativeElement;
    const current = e.text ?? '';
    const token = `{{${key}}}`;
    if (box && document.activeElement === box) {
      const at = box.selectionStart ?? current.length;
      this.patch(e.id, { text: current.slice(0, at) + token + current.slice(box.selectionEnd ?? at) });
    } else this.patch(e.id, { text: current ? `${current} ${token}` : token });
  }

  protected toggleStyle(e: CanvasElement, k: 'bold' | 'italic' | 'underline'): void {
    this.setStyle(e.id, k, !e.style[k]);
  }

  /** Urdu and Arabic read right to left: picking the font sets the direction too. */
  protected setFont(e: CanvasElement, font: ElementStyle['font']): void {
    const rtl = font === 'Urdu' || font === 'Arabic';
    this.patch(e.id, {
      style: {
        ...e.style, font, dir: rtl ? 'Rtl' : e.style.dir === 'Rtl' ? 'Auto' : e.style.dir, align: rtl && e.style.align === 'Left' ? 'Right' : e.style.align,
        lineHeight: font === 'Urdu' ? Math.max(e.style.lineHeight, 1.8) : e.style.lineHeight,
      },
    });
  }

  protected async uploadImage(e: CanvasElement, event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (!/^image\/(png|jpeg|webp|gif)$/.test(file.type)) {
      toast.error('Choose a PNG, JPEG, WebP or GIF picture');
      return;
    }
    try {
      const src = await shrink(file, MAX_IMAGE_CHARS);
      this.patch(e.id, { image: { fit: e.image?.fit ?? 'Contain', src } });
      toast.success('Picture added');
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'Could not read the picture');
    }
  }

  // tables

  protected setColumn(e: CanvasElement, index: number, changes: Partial<TableColumn>, merge = false): void {
    if (!e.table) return;
    this.setTable(e.id, 'columns', e.table.columns.map((c, i) => (i === index ? { ...c, ...changes } : c)), merge);
  }

  protected columnField(e: CanvasElement, index: number, key: unknown): void {
    if (typeof key !== 'string' || !key || !e.table) return;
    const f = this.meta()?.fields[this.design()!.doc]?.find((x) => x.key === key && x.list === e.table!.source);
    const col = e.table.columns[index];
    this.setColumn(e, index, { value: `{{${key}}}`, header: col.header || f?.label || key });
  }

  protected listFields(source: string): CanvasField[] {
    const d = this.design();
    return d ? (this.meta()?.fields[d.doc] ?? []).filter((f) => f.list === source) : [];
  }

  protected moveColumn(e: CanvasElement, index: number, dir: -1 | 1): void {
    if (!e.table) return;
    const cols = [...e.table.columns];
    const j = index + dir;
    if (j < 0 || j >= cols.length) return;
    [cols[index], cols[j]] = [cols[j], cols[index]];
    this.setTable(e.id, 'columns', cols);
  }

  protected removeColumn(e: CanvasElement, index: number): void {
    if (!e.table || e.table.columns.length <= 1) {
      toast.error('A table needs at least one column');
      return;
    }
    this.setTable(e.id, 'columns', e.table.columns.filter((_, i) => i !== index));
  }

  protected addColumn(e: CanvasElement): void {
    if (!e.table) return;
    if (e.table.columns.length >= 20) {
      toast.error('A table has at most 20 columns');
      return;
    }
    const id = newId('col', e.table.columns.map((c) => c.id));
    const avg = e.table.columns.reduce((s, c) => s + c.width, 0) / Math.max(1, e.table.columns.length);
    this.setTable(e.id, 'columns', [...e.table.columns, { id, header: 'Column', headerUr: null, value: '', width: r2(avg), align: 'Left', format: 'Text', dir: 'Auto' }]);
  }

  protected setStripe(e: CanvasElement, on: boolean): void {
    this.setTable(e.id, 'stripeColor', on ? '#F6F5F1' : null);
  }

  protected setFill(e: CanvasElement, on: boolean): void {
    this.setStyle(e.id, e.type === 'Text' || e.type === 'PageNumber' ? 'background' : 'fill', on ? '#F6F5F1' : null);
  }

  // ---------------------------------------------------------------- page

  protected setDoc(doc: CanvasDocType): void {
    const d = this.design();
    if (!d || d.doc === doc) return;
    this.apply({ ...d, doc });
    toast(`Now a ${DOC_LABELS[doc].toLowerCase()} template`, { description: 'The placeholders and sample data follow.' });
  }

  /** Another page size: the design follows it, so nothing falls off the page. */
  protected setFormat(format: PageFormat): void {
    const d = this.design();
    if (!d || d.page.format === format) return;
    const next = pageOf(format, d.page.orientation, d.page.width, d.page.height);
    this.changePage(next);
    toast(`Page set to ${FORMATS.find((f) => f.value === format)?.label}`, { description: 'Everything was fitted to the new page. Undo puts it back.' });
  }

  protected setOrientation(value: unknown): void {
    const d = this.design();
    if (!d || (value !== 'Portrait' && value !== 'Landscape') || d.page.orientation === value) return;
    const p = d.page;
    const next = p.format === 'Custom'
      ? { ...p, orientation: value, width: p.height, height: p.width }
      : { ...pageOf(p.format, value), marginTop: p.marginTop, marginRight: p.marginRight, marginBottom: p.marginBottom, marginLeft: p.marginLeft };
    this.changePage(next as CanvasPage);
  }

  protected setPageSize(k: 'width' | 'height' | 'marginTop' | 'marginRight' | 'marginBottom' | 'marginLeft', value: number): void {
    const d = this.design();
    if (!d) return;
    const p = d.page;
    const limits: Record<typeof k, [number, number]> = {
      width: [40, 1000], height: [isThermal(p.format) ? 60 : 40, 2000], marginTop: [0, 40], marginRight: [0, 40], marginBottom: [0, 40], marginLeft: [0, 40],
    };
    const [min, max] = limits[k];
    const next = { ...p, [k]: Math.min(max, Math.max(min, r2(value))) };
    if (contentWidth(next) < 20 || contentHeight(next) < 20) {
      toast.error('The margins leave too little room on the page');
      return;
    }
    // a roll's length only adds room below; margins and widths fit the design to the new printable area
    if (isThermal(p.format) && k === 'height') this.apply({ ...d, page: next });
    else this.changePage(next);
  }

  private changePage(next: CanvasPage): void {
    const d = this.design();
    if (!d) return;
    this.apply({ ...d, page: next, elements: fitToPage(d.elements, d.page, next) });
    setTimeout(() => this.fit());
  }

  // ---------------------------------------------------------------- keyboard

  protected shortcut(event: KeyboardEvent): void {
    if (!this.design()) return;
    const target = event.target as HTMLElement | null;
    const typing = !!target && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName) || !!target.closest('[role="dialog"],[role="listbox"],[role="combobox"]'));
    const ctrl = event.ctrlKey || event.metaKey;
    const key = event.key.toLowerCase();
    if (ctrl && key === 's') {
      event.preventDefault();
      void this.save();
      return;
    }
    if (typing) return;
    const run = (f: () => void) => { event.preventDefault(); f(); };
    if (ctrl) {
      if (key === 'z' && !event.shiftKey) return run(() => this.undo());
      if (key === 'y' || (key === 'z' && event.shiftKey)) return run(() => this.redo());
      if (key === 'c') return run(() => this.copySelected());
      if (key === 'x') return run(() => this.copySelected(true));
      if (key === 'v') return run(() => this.paste());
      if (key === 'd') return run(() => this.duplicateSelected());
      if (key === 'a') return run(() => this.selectAll());
      if (key === 'g') return run(() => (event.shiftKey ? this.ungroup() : this.group()));
      if (key === 'l') return run(() => this.toggleLock());
      if (event.key === ']' || event.code === 'BracketRight') return run(() => this.arrange(event.shiftKey ? 'front' : 'forward'));
      if (event.key === '[' || event.code === 'BracketLeft') return run(() => this.arrange(event.shiftKey ? 'back' : 'backward'));
      if (key === '=' || key === '+') return run(() => this.zoomStep(1));
      if (key === '-') return run(() => this.zoomStep(-1));
      if (key === '0') return run(() => this.fit());
      return;
    }
    if (this.mode() !== 'edit') return;
    if (key === 'delete' || key === 'backspace') return run(() => this.removeSelected());
    if (key === 'escape') return run(() => this.selection.set([]));
    const step = event.shiftKey ? 5 : 0.5;
    if (key === 'arrowleft') return run(() => this.nudge(-step, 0));
    if (key === 'arrowright') return run(() => this.nudge(step, 0));
    if (key === 'arrowup') return run(() => this.nudge(0, -step));
    if (key === 'arrowdown') return run(() => this.nudge(0, step));
  }

  protected setMode(value: unknown): void {
    if (value !== 'edit' && value !== 'preview') return;
    if (value === this.mode()) return;
    this.mode.set(value);
    if (value === 'preview') this.selection.set([]);
    else {
      // a new frame is made: it starts from the last page drawn
      this.frameReady = false;
      if (this.lastHtml) this.frameHtml.set(this.sanitizer.bypassSecurityTrustHtml(this.lastHtml));
      setTimeout(() => this.fit());
    }
  }

  protected regenerate(): void {
    this.seed.update((s) => (s % 9999) + 1);
    toast('New sample data', { description: 'Other rows, numbers and names.' });
  }
}

/** A picture as a data URL, made smaller (at most 1600 px, then JPEG) when it is too big to keep in the template. */
async function shrink(file: File, maxChars: number): Promise<string> {
  const read = (blob: Blob) => new Promise<string>((ok, fail) => {
    const r = new FileReader();
    r.onload = () => ok(String(r.result));
    r.onerror = () => fail(new Error('Could not read the picture'));
    r.readAsDataURL(blob);
  });
  const url = await read(file);
  if (url.length <= maxChars) return url;
  const img = await new Promise<HTMLImageElement>((ok, fail) => {
    const i = new Image();
    i.onload = () => ok(i);
    i.onerror = () => fail(new Error('Could not read the picture'));
    i.src = url;
  });
  for (const [side, quality] of [[1600, 0.85], [1200, 0.8], [900, 0.75], [600, 0.7]] as const) {
    const k = Math.min(1, side / Math.max(img.width, img.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(img.width * k);
    canvas.height = Math.round(img.height * k);
    const g = canvas.getContext('2d');
    if (g && file.type !== 'image/png') {
      g.fillStyle = '#FFFFFF';
      g.fillRect(0, 0, canvas.width, canvas.height);
    }
    g?.drawImage(img, 0, 0, canvas.width, canvas.height);
    const out = canvas.toDataURL(file.type === 'image/png' ? 'image/png' : 'image/jpeg', quality);
    if (out.length <= maxChars) return out;
    const jpeg = canvas.toDataURL('image/jpeg', quality);
    if (jpeg.length <= maxChars) return jpeg;
  }
  throw new Error('The picture is too big. Use one under about 600 KB.');
}
