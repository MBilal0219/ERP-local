import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, signal, untracked, viewChild } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideAlignCenter, lucideAlignLeft, lucideAlignRight, lucideArrowDown, lucideArrowLeft, lucideArrowUp, lucideBold, lucideBuilding2, lucideCopy, lucideEye,
  lucideEyeOff, lucideFileDown, lucideGitBranch, lucideImage, lucideLanguages, lucideMapPin, lucideMinus, lucideMove, lucidePhone, lucidePlus,
  lucideQrCode, lucideQuote, lucideReceipt, lucideRedo2, lucideRotateCcw, lucideTrash2, lucideType, lucideUndo2,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSliderImports } from '@spartan-ng/helm/slider';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { PaperSize, PrintDocumentKind, saveBlob } from '../../../../core/print/print.service';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { DesignerHistory } from '../../../products/pages/label-designer/designer-history';
import { Box, boxFrom, clampGroupMove, hitsInBox } from '../../../products/pages/label-designer/designer-selection';
import {
  BLOCK_LABELS, BlockKey, CANVAS_WIDTH, COLOR_SWATCHES, DOCUMENT_LABELS, ELEMENT_LABELS, ElementAlign, FIXED_BLOCKS, HeaderElement, HeaderElementKind,
  PAPERS, PreviewRequest, PrintDesign, PrintPreset, PrintSetting, PrintSettingsApi, PrintTemplate, settingDraft, ThermalDesign,
} from '../print-settings.api';
import { blockStyle, orderedKeys, patchBlock, swapBlocks } from './page-blocks';

/** What the page shows: a document on sample data, or the letterhead alone. */
type Target = PrintDocumentKind | 'Blank';

const ICONS: Record<HeaderElementKind, string> = {
  Logo: 'lucideImage', Name: 'lucideBuilding2', NameUr: 'lucideLanguages', Tagline: 'lucideQuote', Address: 'lucideMapPin', Contact: 'lucidePhone',
  Tax: 'lucideReceipt', Branch: 'lucideGitBranch', Text: 'lucideType', Line: 'lucideMinus', Qr: 'lucideQrCode',
};

/** Sizes a new letterhead item starts with (mm; font px). */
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

const OPTIONS = {
  radius: [{ value: 'None', label: 'Square' }, { value: 'Small', label: 'Small' }, { value: 'Round', label: 'Round' }],
  border: [{ value: 'None', label: 'None' }, { value: 'Thin', label: 'Thin' }, { value: 'Thick', label: 'Thick' }],
  table: [{ value: 'Grid', label: 'Full grid' }, { value: 'Rows', label: 'Rows only' }, { value: 'Zebra', label: 'Striped' }],
  font: [{ value: 'Sans', label: 'Sans' }, { value: 'Serif', label: 'Serif' }, { value: 'Narrow', label: 'Narrow' }],
  fontSize: [{ value: 'Small', label: 'Small' }, { value: 'Normal', label: 'Normal' }, { value: 'Large', label: 'Large' }],
  header: [{ value: 'Auto', label: 'Ready layout' }, { value: 'Custom', label: 'Place it myself' }],
  target: [{ value: 'SaleInvoice', label: 'Invoice' }, { value: 'Voucher', label: 'Voucher' }, { value: 'Blank', label: 'Blank letterhead' }],
  mode: [{ value: 'edit', label: 'Edit' }, { value: 'preview', label: 'Preview' }],
} as const;

const MAX_ELEMENTS = 24;
const PX_PER_MM = 96 / 25.4;
const snap = (v: number) => Math.round(v * 2) / 2;
const clamp = (v: number, min: number, max: number) => Math.min(Math.max(v, min), max);
const EMPTY_PAGE = '<!doctype html><html><head></head><body></body></html>';

interface Rect { x: number; y: number; w: number; h: number }
interface BlockBox { key: BlockKey; rect: Rect; direct: boolean }
/** Where things sit on the drawn page (px inside the frame, before the page is scaled to fit). */
interface Geometry {
  lh: Rect | null;
  /** The custom letterhead's canvas and its px per mm. */
  canvas: (Rect & { k: number }) | null;
  blocks: BlockBox[];
  height: number;
}

interface Drag { mode: 'move' | 'resize' | 'height'; x: number; y: number; start: HeaderElement | null; group: HeaderElement[]; height: number; recorded: boolean }
interface Marquee { x0: number; y0: number; additive: boolean; base: string[]; moved: boolean }

/**
 * Print settings → Templates → a template designed on the page (module 01d print designer). The real page, drawn by the
 * server on sample data, is edited in place: letterhead items are dragged, resized and sized where they print; each part
 * of the body (details, Bill to, table, totals, words, terms, signatures, footer) is chosen to change its text size, hide it
 * or move it up and down. Undo / redo, Preview shows the page as the file prints, Sample PDF downloads it. The left panel
 * holds the colour, shapes, fonts and receipt sizes.
 */
@Component({
  selector: 'app-template-designer-page',
  imports: [
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSliderImports,
    HlmSpinnerImports, HlmSwitchImports, HlmToggleGroupImports, FormErrorAlert, FormSection, PageHeader,
  ],
  providers: [
    provideIcons({
      lucideAlignCenter, lucideAlignLeft, lucideAlignRight, lucideArrowDown, lucideArrowLeft, lucideArrowUp, lucideBold, lucideBuilding2, lucideCopy, lucideEye,
      lucideEyeOff, lucideFileDown, lucideGitBranch, lucideImage, lucideLanguages, lucideMapPin, lucideMinus, lucideMove, lucidePhone, lucidePlus,
      lucideQrCode, lucideQuote, lucideReceipt, lucideRedo2, lucideRotateCcw, lucideTrash2, lucideType, lucideUndo2,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './template-designer.html',
})
export class TemplateDesignerPage {
  private readonly api = inject(PrintSettingsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly confirm = inject(ConfirmService);

  protected readonly options = OPTIONS;
  protected readonly swatches = COLOR_SWATCHES;
  protected readonly papers = PAPERS;
  protected readonly kinds = Object.keys(ICONS) as HeaderElementKind[];
  protected readonly icons = ICONS;
  protected readonly elementLabels = ELEMENT_LABELS;
  protected readonly blockLabels = BLOCK_LABELS;
  protected readonly docLabels = DOCUMENT_LABELS;
  protected readonly maxElements = MAX_ELEMENTS;
  protected readonly Math = Math;

  private readonly id = this.route.snapshot.paramMap.get('id') ?? '';
  protected readonly template = signal<PrintTemplate | null>(null);
  protected readonly presets = signal<PrintPreset[]>([]);
  private readonly settings = signal<PrintSetting[]>([]);
  protected readonly name = signal('');
  protected readonly design = signal<PrintDesign | null>(null);

  protected readonly target = signal<Target>(this.initialTarget());
  protected readonly paper = signal<PaperSize>('A4');
  protected readonly mode = signal<'edit' | 'preview'>('edit');

  protected readonly error = signal<string | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly downloading = signal(false);
  protected readonly busy = signal(false);
  protected readonly previewError = signal<string | null>(null);

  protected readonly canUndo = signal(false);
  protected readonly canRedo = signal(false);
  protected readonly selectedIds = signal<string[]>([]);
  protected readonly selectedId = signal<string | null>(null);
  protected readonly selectedBlock = signal<BlockKey | null>(null);
  protected readonly marqueeBox = signal<Box | null>(null);

  /** The page as drawn, and how much it is scaled down to fit. */
  protected readonly geo = signal<Geometry | null>(null);
  protected readonly stageWidth = signal(800);
  protected readonly emptyPage = EMPTY_PAGE;

  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');
  private readonly stage = viewChild<ElementRef<HTMLElement>>('stage');
  private readonly overlay = viewChild<ElementRef<HTMLElement>>('overlay');
  private readonly history = new DesignerHistory();
  private drag: Drag | null = null;
  private marquee: Marquee | null = null;
  private lastKeyAt = 0;
  private html = signal<string | null>(null);
  private frameReady = signal(false);

  protected readonly thermal = computed(() => this.paper().startsWith('Thermal') && this.target() !== 'Blank');
  protected readonly custom = computed(() => this.design()?.header === 'Custom' && !this.thermal());
  protected readonly elements = computed(() => this.design()?.elements ?? []);
  protected readonly selected = computed(() => this.elements().find((e) => e.id === this.selectedId()) ?? null);
  protected readonly blockSel = computed(() => {
    const key = this.selectedBlock();
    const d = this.design();
    return key && d ? { key, style: blockStyle(d, key), box: this.geo()?.blocks.find((b) => b.key === key) ?? null } : null;
  });
  protected readonly hiddenBlocks = computed(() => (this.design()?.blocks ?? []).filter((b) => b.hidden).map((b) => b.key));
  protected readonly dirty = computed(() => {
    const t = this.template();
    const d = this.design();
    return !!t && !!d && (this.name().trim() !== t.name || JSON.stringify(d) !== JSON.stringify(t.design));
  });
  protected readonly ready = computed(() => this.presets().find((p) => p.preset === this.design()?.preset) ?? null);
  protected readonly isReady = computed(() => {
    const r = this.ready();
    return !!r && JSON.stringify(r.design) === JSON.stringify(this.design());
  });

  /** The page's width in the frame: the paper plus a little grey around it. */
  protected readonly pageWidth = computed(() => {
    const mm = { A4: 210, A5: 148, Thermal80: 80, Thermal58: 58 }[this.target() === 'Blank' && this.paper().startsWith('Thermal') ? 'A4' : this.paper()];
    return Math.ceil(mm * PX_PER_MM) + 24;
  });
  protected readonly scale = computed(() => Math.min(1, (this.stageWidth() - 2) / this.pageWidth()));
  protected readonly pageHeight = computed(() => this.geo()?.height ?? 1123);

  protected readonly request = computed<PreviewRequest | null>(() => {
    const d = this.design();
    const target = this.target();
    const kind: PrintDocumentKind = target === 'Blank' ? 'SaleInvoice' : target;
    const s = this.settings().find((x) => x.kind === kind);
    if (!d || !s) return null;
    return { kind, settings: { ...settingDraft(s), paper: this.paper() }, letterhead: null, design: d, blank: target === 'Blank' };
  });

  constructor() {
    void this.load();
    const destroy = inject(DestroyRef);
    // the page: drawn a moment after the last change
    let timer: ReturnType<typeof setTimeout> | undefined;
    let asked = 0;
    destroy.onDestroy(() => clearTimeout(timer));
    effect(() => {
      const request = this.request();
      if (!request) return;
      clearTimeout(timer);
      timer = setTimeout(() => untracked(async () => {
        const ask = ++asked;
        this.busy.set(true);
        try {
          const doc = await firstValueFrom(this.api.preview(request));
          if (ask !== asked) return;
          this.html.set(doc.html);
          this.previewError.set(null);
        } catch (error) {
          if (ask === asked) this.previewError.set(problemMessage(error));
        } finally {
          if (ask === asked) this.busy.set(false);
        }
      }), 250);
    });
    // the new page goes into the frame in place (no blank flash), then is measured
    effect(() => {
      const html = this.html();
      if (!html || !this.frameReady()) return;
      untracked(() => this.draw(html));
    });
    const observer = new ResizeObserver(([entry]) => this.stageWidth.set(entry.contentRect.width));
    effect(() => {
      const el = this.stage()?.nativeElement;
      if (el) observer.observe(el);
    });
    destroy.onDestroy(() => observer.disconnect());
  }

  private initialTarget(): Target {
    const doc = this.route.snapshot.queryParamMap.get('doc');
    return doc === 'Voucher' || doc === 'Blank' ? doc : 'SaleInvoice';
  }

  private async load(): Promise<void> {
    try {
      const [template, presets, settings] = await Promise.all([
        firstValueFrom(this.api.template(this.id)), firstValueFrom(this.api.presets()), firstValueFrom(this.api.settings()),
      ]);
      this.presets.set(presets);
      this.settings.set(settings);
      this.template.set(template);
      this.name.set(template.name);
      this.design.set(structuredClone(template.design));
      this.history.reset(JSON.stringify(template.design));
      this.refreshHistory();
      const kind = this.target() === 'Blank' ? 'SaleInvoice' : this.target();
      this.paper.set(settings.find((s) => s.kind === kind)?.paper ?? 'A4');
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  // ---- the frame -----------------------------------------------------------------------------------------------------
  protected frameLoaded(): void {
    this.frameReady.set(true);
  }

  private frameDoc(): Document | null {
    return this.frame()?.nativeElement.contentDocument ?? null;
  }

  private draw(html: string): void {
    const doc = this.frameDoc();
    if (!doc) return;
    const next = new DOMParser().parseFromString(html, 'text/html');
    doc.head.innerHTML = next.head.innerHTML;
    doc.body.className = next.body.className;
    doc.body.innerHTML = next.body.innerHTML;
    this.measure();
    requestAnimationFrame(() => this.measure());
    setTimeout(() => this.measure(), 200);
    void doc.fonts?.ready.then(() => this.measure());
  }

  /** Finds the letterhead, its canvas and each part of the body on the first copy. */
  private measure(): void {
    const doc = this.frameDoc();
    const copy = doc?.querySelector<HTMLElement>('.copy');
    if (!doc || !copy) return;
    const rect = (el: Element): Rect => {
      const r = el.getBoundingClientRect();
      return { x: r.left, y: r.top, w: r.width, h: r.height };
    };
    const lh = copy.querySelector('[data-block="lh"]');
    const canvasEl = copy.querySelector('.lh-canvas');
    const canvas = canvasEl ? { ...rect(canvasEl), k: rect(canvasEl).w / CANVAS_WIDTH } : null;
    const blocks = [...copy.querySelectorAll<HTMLElement>('.blk[data-block]')]
      .map((el) => ({ key: el.dataset['block'] as BlockKey, rect: rect(el), direct: !!el.parentElement?.classList.contains('body') }))
      .filter((b) => b.rect.h > 0);
    this.geo.set({ lh: lh ? rect(lh) : null, canvas, blocks, height: Math.ceil(doc.documentElement.scrollHeight) });
  }

  /** Moves letterhead items in the drawn page at once (the server draws them again a moment later). */
  private patchFrame(elements: HeaderElement[]): void {
    const doc = this.frameDoc();
    if (!doc) return;
    for (const e of elements)
      doc.querySelectorAll<HTMLElement>(`.el[data-el="${CSS.escape(e.id)}"]`).forEach((el) => {
        el.style.left = `${e.x}mm`;
        el.style.top = `${e.y}mm`;
        el.style.width = `${e.w}mm`;
        el.style.height = `${e.h}mm`;
      });
  }

  // ---- changes and history ---------------------------------------------------------------------------------------------
  private commit(next: PrintDesign, merge = false): void {
    if (!this.history.record(JSON.stringify(next), merge)) return;
    this.design.set(next);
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
    const d = JSON.parse(state) as PrintDesign;
    this.design.set(d);
    const ids = new Set(d.elements.map((e) => e.id));
    this.setSelection(this.selectedIds().filter((id) => ids.has(id)));
    this.refreshHistory();
  }

  protected setDesign<K extends keyof PrintDesign>(key: K, value: PrintDesign[K], merge = false): void {
    const d = this.design();
    if (d) this.commit({ ...d, [key]: value }, merge);
  }

  /** A toggle group's value (ignores the empty value a second click on the chosen item sends). */
  protected pick<K extends keyof PrintDesign>(key: K, value: unknown): void {
    if (typeof value === 'string' && value) this.setDesign(key, value as PrintDesign[K]);
  }

  protected setColor(event: Event): void {
    const value = (event.target as HTMLInputElement).value.trim();
    if (/^#[0-9a-fA-F]{6}$/.test(value)) this.setDesign('color', value.toUpperCase());
  }

  protected slide(key: 'nameSize' | 'urduSize', value: number[]): void {
    if (typeof value[0] === 'number') this.setDesign(key, value[0], true);
  }

  protected slideThermal<K extends keyof ThermalDesign>(key: K, value: number[]): void {
    const d = this.design();
    if (d && typeof value[0] === 'number') this.commit({ ...d, thermal: { ...d.thermal, [key]: value[0] } }, true);
  }

  protected setHeader(value: unknown): void {
    if (value === 'Custom') this.placeMyself();
    else this.pick('header', value);
  }

  /** From the ready layout to items placed by hand: the ready design's own items (or Classic's) to start from. */
  protected placeMyself(): void {
    const d = this.design();
    if (!d) return;
    const own = this.ready()?.design.elements ?? [];
    const classic = this.presets().find((p) => p.preset === 'Classic')?.design;
    const elements = d.elements.length ? d.elements : own.length ? own : (classic?.elements ?? []);
    const headerHeight = d.elements.length || own.length ? d.headerHeight : (classic?.headerHeight ?? d.headerHeight);
    this.commit({ ...d, header: 'Custom', elements: structuredClone(elements), headerHeight });
    toast('Letterhead items can be moved', { description: 'Drag them on the page; the corner handle resizes.' });
  }

  protected slideHeight(value: number[]): void {
    if (typeof value[0] === 'number') this.setHeight(value[0], true);
  }

  private setHeight(value: number, merge: boolean): void {
    const d = this.design();
    if (!d) return;
    const H = clamp(snap(value), 15, 70);
    // items keep inside the new height: moved up, then shortened
    const elements = d.elements.map((e) => {
      const h = Math.min(e.h, H);
      return { ...e, h, y: Math.min(e.y, H - h) };
    });
    this.commit({ ...d, headerHeight: H, elements }, merge);
  }

  /** Back to the ready design as it ships. */
  protected async reset(): Promise<void> {
    const ready = this.ready();
    if (!ready || this.isReady()) return;
    const ok = await this.confirm.ask({
      title: `Reset to the ${ready.preset} design?`,
      description: 'Colour, fonts, the letterhead and every part of the page go back to how the ready design ships. Undo takes it back; nothing is saved until you press Save.',
      confirmLabel: 'Reset',
    });
    if (!ok) return;
    this.commit(structuredClone(ready.design));
    this.selectOnly(null);
    toast(`Reset to ${ready.preset}`, { description: 'Save to keep it.' });
  }

  protected async discard(): Promise<void> {
    const t = this.template();
    if (!t || !this.dirty()) return;
    const ok = await this.confirm.ask({ title: 'Discard your changes?', description: 'The template goes back to how it was last saved.', confirmLabel: 'Discard' });
    if (!ok) return;
    this.name.set(t.name);
    this.commit(structuredClone(t.design));
    toast('Changes discarded');
  }

  protected async save(): Promise<void> {
    const d = this.design();
    if (!d || this.pending() || !this.dirty()) return;
    this.pending.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.saveTemplate(this.id, { name: this.name().trim(), design: d }));
      this.template.set(saved);
      this.name.set(saved.name);
      this.design.set(structuredClone(saved.design));
      this.history.rebase(JSON.stringify(saved.design));
      toast.success(`Template "${saved.name}" saved`, {
        description: saved.usedBy.length ? `${saved.usedBy.map((k) => DOCUMENT_LABELS[k]).join(' and ')} print with it.` : 'Choose it for a document in its tab.',
      });
    } catch (error) {
      this.error.set(problemMessage(error));
      toastError(error);
    } finally {
      this.pending.set(false);
    }
  }

  protected async samplePdf(): Promise<void> {
    const request = this.request();
    if (!request) return;
    this.downloading.set(true);
    try {
      const name = request.blank ? 'letterhead.pdf' : `${this.name().trim() || 'template'} sample.pdf`;
      saveBlob(await firstValueFrom(this.api.previewPdf(request)), name);
      toast.success(request.blank ? 'Blank letterhead downloaded' : 'Sample PDF downloaded');
    } catch (error) {
      toastError(error);
    } finally {
      this.downloading.set(false);
    }
  }

  protected setTarget(value: unknown): void {
    if (typeof value === 'string' && value) {
      this.target.set(value as Target);
      this.selectedBlock.set(null);
    }
  }

  protected setPaper(value: unknown): void {
    if (typeof value === 'string' && value) this.paper.set(value as PaperSize);
  }

  protected setMode(value: unknown): void {
    if (value === 'edit' || value === 'preview') {
      this.mode.set(value);
      if (value === 'preview') this.clearSelection();
    }
  }

  // ---- body blocks -----------------------------------------------------------------------------------------------------
  protected isFixed(key: BlockKey): boolean {
    return FIXED_BLOCKS.includes(key);
  }

  protected selectBlock(event: PointerEvent, key: BlockKey): void {
    if (event.button !== 0) return;
    event.stopPropagation();
    this.focusOverlay();
    this.selectOnly(null);
    this.selectedBlock.set(key);
  }

  protected scaleBlock(key: BlockKey, step: number): void {
    const d = this.design();
    if (d) this.commit(patchBlock(d, key, { scale: clamp(blockStyle(d, key).scale + step, 70, 160) }));
  }

  protected slideBlock(key: BlockKey, value: number[]): void {
    const d = this.design();
    if (d && typeof value[0] === 'number') this.commit(patchBlock(d, key, { scale: value[0] }), true);
  }

  protected hideBlock(key: BlockKey, hidden = true): void {
    const d = this.design();
    if (!d || (hidden && this.isFixed(key))) return;
    this.commit(patchBlock(d, key, { hidden }));
    if (hidden) {
      this.selectedBlock.set(null);
      toast(`${BLOCK_LABELS[key]} hidden`, { description: 'Show it again from the chips above the page.' });
    }
  }

  /** The part above or below on this page that a part can swap with (only parts directly in the body move). */
  protected neighbour(key: BlockKey, dir: -1 | 1): BlockKey | null {
    const d = this.design();
    const boxes = this.geo()?.blocks.filter((b) => b.direct) ?? [];
    if (!d || !boxes.some((b) => b.key === key)) return null;
    const shown = new Set(boxes.map((b) => b.key));
    const keys = orderedKeys(d).filter((k) => shown.has(k));
    return keys[keys.indexOf(key) + dir] ?? null;
  }

  protected moveBlock(key: BlockKey, dir: -1 | 1): void {
    const d = this.design();
    const other = this.neighbour(key, dir);
    if (d && other) this.commit(swapBlocks(d, key, other));
  }

  // ---- letterhead items --------------------------------------------------------------------------------------------
  protected add(kind: HeaderElementKind): void {
    const d = this.design();
    if (!d || d.elements.length >= MAX_ELEMENTS) return;
    if (d.header !== 'Custom') this.placeMyself();
    const now = this.design()!;
    const base = NEW[kind];
    const H = now.headerHeight;
    const h = Math.min(base.h, H);
    const el: HeaderElement = {
      id: `${kind.toLowerCase()}-${Math.random().toString(36).slice(2, 6)}`, kind, x: 0, y: kind === 'Line' ? H - h : 0, ...base, h,
      text: kind === 'Text' ? 'Your text' : null,
    };
    this.commit({ ...now, elements: [...now.elements, el] });
    this.selectOnly(el.id);
    this.focusOverlay();
  }

  protected patch(id: string, change: Partial<HeaderElement>, merge = false): void {
    const d = this.design();
    if (!d) return;
    const H = d.headerHeight;
    this.commit({
      ...d,
      elements: d.elements.map((e) => {
        if (e.id !== id) return e;
        const n = { ...e, ...change };
        n.w = clamp(n.w, 1, CANVAS_WIDTH);
        n.h = clamp(n.h, 0.5, H);
        n.x = clamp(n.x, 0, CANVAS_WIDTH - n.w);
        n.y = clamp(n.y, 0, H - n.h);
        n.size = n.size ? clamp(n.size, 6, 48) : n.size;
        return n;
      }),
    }, merge);
  }

  protected hasText(e: HeaderElement): boolean {
    return !['Logo', 'Line', 'Qr'].includes(e.kind);
  }

  protected setAlign(id: string, value: unknown): void {
    if (typeof value === 'string' && value) this.patch(id, { align: value as ElementAlign });
  }

  protected setText(id: string, event: Event): void {
    const v = (event.target as HTMLInputElement).value;
    this.patch(id, { text: v.trim() ? v : null }, true);
  }

  protected slideSize(id: string, value: number[]): void {
    if (typeof value[0] === 'number') this.patch(id, { size: value[0] }, true);
  }

  protected removeSelected(): void {
    const d = this.design();
    const ids = new Set(this.selectedIds());
    if (!d || !ids.size) return;
    this.commit({ ...d, elements: d.elements.filter((e) => !ids.has(e.id)) });
    this.selectOnly(null);
  }

  protected duplicateSelected(): void {
    const d = this.design();
    const ids = new Set(this.selectedIds());
    if (!d) return;
    const copies = d.elements.filter((e) => ids.has(e.id)).slice(0, MAX_ELEMENTS - d.elements.length)
      .map((e) => ({ ...e, id: `${e.kind.toLowerCase()}-${Math.random().toString(36).slice(2, 6)}`, x: Math.min(e.x + 2, CANVAS_WIDTH - e.w),
        y: Math.min(e.y + 2, d.headerHeight - e.h) }));
    if (!copies.length) return;
    this.commit({ ...d, elements: [...d.elements, ...copies] });
    this.setSelection(copies.map((c) => c.id));
  }

  // ---- selection -------------------------------------------------------------------------------------------------------
  protected isSelected(id: string): boolean {
    return this.selectedIds().includes(id);
  }

  protected selectOnly(id: string | null): void {
    this.selectedIds.set(id ? [id] : []);
    this.selectedId.set(id);
    if (id) this.selectedBlock.set(null);
  }

  protected clearSelection(): void {
    this.selectOnly(null);
    this.selectedBlock.set(null);
  }

  private setSelection(ids: string[]): void {
    this.selectedIds.set(ids);
    if (!ids.includes(this.selectedId() ?? '')) this.selectedId.set(ids.at(-1) ?? null);
    if (ids.length) this.selectedBlock.set(null);
  }

  private toggle(id: string): void {
    const ids = this.selectedIds();
    if (ids.includes(id)) this.setSelection(ids.filter((x) => x !== id));
    else {
      this.selectedIds.set([...ids, id]);
      this.selectedId.set(id);
      this.selectedBlock.set(null);
    }
  }

  private focusOverlay(): void {
    this.overlay()?.nativeElement.focus({ preventScroll: true });
  }

  // ---- pointer: drag, resize, letterhead height, select box ------------------------------------------------------------
  /** Screen px per letterhead mm. */
  protected k(): number {
    return (this.geo()?.canvas?.k ?? 1) * this.scale();
  }

  protected elementDown(event: PointerEvent, el: HeaderElement, mode: 'move' | 'resize'): void {
    if (event.button !== 0) return;
    event.stopPropagation();
    event.preventDefault();
    this.focusOverlay();
    if (mode === 'move' && (event.ctrlKey || event.metaKey || event.shiftKey)) {
      this.toggle(el.id);
      return;
    }
    if (mode === 'resize' || !this.isSelected(el.id)) this.selectOnly(el.id);
    else this.selectedId.set(el.id);
    this.overlay()?.nativeElement.setPointerCapture(event.pointerId);
    const ids = new Set(this.selectedIds());
    this.drag = { mode, x: event.clientX, y: event.clientY, start: el, group: this.elements().filter((e) => ids.has(e.id)), height: 0, recorded: false };
  }

  protected heightDown(event: PointerEvent): void {
    if (event.button !== 0) return;
    event.stopPropagation();
    event.preventDefault();
    this.overlay()?.nativeElement.setPointerCapture(event.pointerId);
    this.drag = { mode: 'height', x: event.clientX, y: event.clientY, start: null, group: [], height: this.design()?.headerHeight ?? 30, recorded: false };
  }

  protected canvasDown(event: PointerEvent, canvas: HTMLElement): void {
    if (event.button !== 0 || event.target !== canvas) return;
    event.stopPropagation();
    this.focusOverlay();
    this.selectedBlock.set(null);
    this.canvasEl = canvas;
    const [x, y] = this.toMm(event, canvas);
    const additive = event.ctrlKey || event.metaKey || event.shiftKey;
    this.marquee = { x0: x, y0: y, additive, base: additive ? this.selectedIds() : [], moved: false };
    this.overlay()?.nativeElement.setPointerCapture(event.pointerId);
  }

  private canvasEl: HTMLElement | null = null;

  private toMm(event: PointerEvent, canvas: HTMLElement): [number, number] {
    const r = canvas.getBoundingClientRect();
    const H = this.design()?.headerHeight ?? 30;
    return [clamp((event.clientX - r.left) / this.k(), 0, CANVAS_WIDTH), clamp((event.clientY - r.top) / this.k(), 0, H)];
  }

  protected backgroundDown(event: PointerEvent): void {
    if (event.button !== 0) return;
    this.focusOverlay();
    this.clearSelection();
  }

  protected pointerMove(event: PointerEvent): void {
    const m = this.marquee;
    if (m && this.canvasEl) {
      const [x, y] = this.toMm(event, this.canvasEl);
      const box = boxFrom(m.x0, m.y0, x, y);
      if (box.w < 0.5 && box.h < 0.5) return;
      m.moved = true;
      this.marqueeBox.set(box);
      this.setSelection([...new Set([...m.base, ...hitsInBox(this.elements(), box)])]);
      return;
    }
    const drag = this.drag;
    const d = this.design();
    if (!drag || !d) return;
    const dx = (event.clientX - drag.x) / this.k();
    const dy = (event.clientY - drag.y) / this.k();
    const H = d.headerHeight;
    let next: HeaderElement[];
    if (drag.mode === 'height') {
      this.setHeight(drag.height + dy, drag.recorded);
      drag.recorded = true;
      return;
    } else if (drag.mode === 'move') {
      const [cx, cy] = clampGroupMove(drag.group, snap(dx), snap(dy), CANVAS_WIDTH, H);
      const moved = new Map(drag.group.map((g) => [g.id, g]));
      next = d.elements.map((e) => {
        const g = moved.get(e.id);
        return g ? { ...e, x: snap(g.x + cx), y: snap(g.y + cy) } : e;
      });
    } else {
      const s = drag.start!;
      next = d.elements.map((e) => (e.id === s.id
        ? { ...e, w: clamp(snap(s.w + dx), 2, CANVAS_WIDTH - s.x), h: clamp(snap(s.h + dy), 0.5, H - s.y) }
        : e));
    }
    this.commit({ ...d, elements: next }, drag.recorded);
    this.patchFrame(next.filter((e) => this.isSelected(e.id)));
    drag.recorded = true;
  }

  protected pointerUp(): void {
    const m = this.marquee;
    if (m && !m.moved && !m.additive) this.selectOnly(null);
    this.marquee = null;
    this.marqueeBox.set(null);
    this.drag = null;
  }

  /** Arrows move the chosen items 0.5 mm (Shift: 5 mm), Alt + arrows resize; Delete removes an item or hides a part. */
  protected keydown(event: KeyboardEvent): void {
    const ctrl = event.ctrlKey || event.metaKey;
    const key = event.key.toLowerCase();
    if (ctrl && key === 'z') return this.handled(event, event.shiftKey ? () => this.redo() : () => this.undo());
    if (ctrl && key === 'y') return this.handled(event, () => this.redo());
    if (ctrl && key === 's') return this.handled(event, () => void this.save());
    if (ctrl && key === 'a' && this.custom()) return this.handled(event, () => this.setSelection(this.elements().map((e) => e.id)));
    if (ctrl && key === 'd') return this.handled(event, () => this.duplicateSelected());
    if (event.key === 'Escape') return this.handled(event, () => this.clearSelection());
    if (event.key === 'Delete' || event.key === 'Backspace') {
      const block = this.selectedBlock();
      return this.handled(event, () => (block ? this.hideBlock(block) : this.removeSelected()));
    }
    const step = event.shiftKey ? 5 : 0.5;
    const delta: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
    const move = delta[event.key];
    const d = this.design();
    if (!move || !d) return;
    const block = this.selectedBlock();
    if (block && move[0] === 0) return this.handled(event, () => this.moveBlock(block, move[1] < 0 ? -1 : 1));
    if (!this.selectedIds().length) return;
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
    const group = d.elements.filter((x) => ids.has(x.id));
    const [cx, cy] = clampGroupMove(group, move[0], move[1], CANVAS_WIDTH, d.headerHeight);
    const next = d.elements.map((x) => (ids.has(x.id) ? { ...x, x: snap(x.x + cx), y: snap(x.y + cy) } : x));
    this.commit({ ...d, elements: next }, merge);
    this.patchFrame(next.filter((x) => ids.has(x.id)));
  }

  private handled(event: KeyboardEvent, action: () => void): void {
    event.preventDefault();
    action();
  }
}
