import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowDown, lucideArrowUp, lucideBarcode, lucideCopy, lucideImage, lucideMinus, lucidePlus, lucideQrCode, lucideSquare, lucideTrash2,
  lucideType, lucideTextCursorInput, lucideRedo2, lucideUndo2,
} from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { isSquare, MAX_LOGO_PERCENT, scanCheck } from '../../../../shared/components/barcode/barcode-render';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { CodeScan } from '../../components/code-scan/code-scan';
import { codeValue, CONTENT_TOKENS } from '../../components/label-view/label-content';
import { LabelView, PX_PER_MM } from '../../components/label-view/label-view';
import { BarcodesApi, BarcodeSymbology, SYMBOLOGIES } from '../../data-access/barcodes.api';
import {
  fieldLabel, LABEL_FIELDS, LABEL_TARGETS, LabelAlign, LabelData, LabelDesign, LabelElement, LabelElementKind, LabelsApi, LabelSheet, LabelTarget,
  QrContent, PrinterProfile, SaveLabelTemplate } from '../../data-access/labels.api';
import { ProductLookup } from '../../data-access/products.api';
import { DesignerHistory } from './designer-history';
import { Box, boxFrom, clampGroupMove, hitsInBox } from './designer-selection';

/** Common roll label sizes (mm). */
export const LABEL_SIZES: { w: number; h: number }[] = [
  { w: 50, h: 25 }, { w: 38, h: 25 }, { w: 40, h: 30 }, { w: 60, h: 40 }, { w: 100, h: 50 }, { w: 100, h: 150 },
];

/** Common A4 sticker sheets: label size and grid. */
export const SHEET_PRESETS: { key: string; label: string; w: number; h: number; sheet: Partial<LabelSheet> }[] = [
  { key: 'a4-24', label: 'A4 · 3 × 8 (70 × 37 mm)', w: 70, h: 37, sheet: { columns: 3, rows: 8, gapXMm: 0, gapYMm: 0, marginTopMm: 0.5, marginLeftMm: 0 } },
  { key: 'a4-21', label: 'A4 · 3 × 7 (70 × 42.3 mm)', w: 70, h: 42.3, sheet: { columns: 3, rows: 7, gapXMm: 0, gapYMm: 0, marginTopMm: 0.3, marginLeftMm: 0 } },
  { key: 'a4-40', label: 'A4 · 4 × 10 (48.5 × 25.4 mm)', w: 48.5, h: 25.4, sheet: { columns: 4, rows: 10, gapXMm: 0, gapYMm: 0, marginTopMm: 21.5, marginLeftMm: 8 } },
  { key: 'a4-65', label: 'A4 · 5 × 13 (38.1 × 21.2 mm)', w: 38.1, h: 21.2, sheet: { columns: 5, rows: 13, gapXMm: 2.5, gapYMm: 0, marginTopMm: 10.7, marginLeftMm: 4.7 } },
  { key: 'a4-14', label: 'A4 · 2 × 7 (99.1 × 38.1 mm)', w: 99.1, h: 38.1, sheet: { columns: 2, rows: 7, gapXMm: 2.5, gapYMm: 0, marginTopMm: 15.1, marginLeftMm: 4.7 } },
];

const ROLL: LabelSheet = { layout: 'Roll', pageWidthMm: 210, pageHeightMm: 297, columns: 1, rows: 1, gapXMm: 0, gapYMm: 0, marginTopMm: 0, marginLeftMm: 0 };
const MIN_SQUARE = 8;
const MIN_BARS = 4;
const snap = (v: number) => Math.round(v * 2) / 2;
const clamp = (v: number, lo: number, hi: number) => Math.min(Math.max(v, lo), Math.max(lo, hi));
const round2 = (v: number) => Math.round(v * 100) / 100;

let nextId = 1;
const newId = () => `e${Date.now().toString(36)}${nextId++}`;

interface Drag {
  id: string;
  mode: 'move' | 'resize';
  x: number;
  y: number;
  start: LabelElement;
  /** Every selected element as it was when the drag began (moved together). */
  group: LabelElement[];
}

/** A box being drawn on empty canvas to select what it touches (mm). */
interface Marquee {
  x0: number;
  y0: number;
  additive: boolean;
  base: string[];
  moved: boolean;
}

/** "New label", else "New label 2", "New label 3"… so a new template never clashes with one already saved. */
export function uniqueName(base: string, taken: string[]): string {
  const used = new Set(taken.map((n) => n.trim().toLowerCase()));
  if (!used.has(base.toLowerCase())) return base;
  for (let i = 2; ; i++) if (!used.has(`${base} ${i}`.toLowerCase())) return `${base} ${i}`;
}

/** What the designer edits; compared with the saved copy to know about unsaved changes. */
interface Draft {
  name: string;
  targetType: LabelTarget;
  widthMm: number;
  heightMm: number;
  design: LabelDesign;
  isDefault: boolean;
  isActive: boolean;
  starterKey: string | null;
  printerProfileId: string | null;
}

/**
 * Products → Barcode settings → Templates → designer (module 06b step 2). The label at real proportions on a mm grid:
 * elements are added from the left, dragged (snapped to 0.5 mm) or moved with the arrow keys, and edited on the right.
 * The preview uses a real item (scan or type its code). Saving checks the design and that every code still scans.
 */
@Component({
  selector: 'app-label-designer-page',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    DecimalPipe, RouterLink, NgIcon, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, HlmSwitchImports,
    HlmToggleGroupImports, HlmTooltipImports, CodeScan, FormErrorAlert, LabelView, PageHeader, SelectImports,
  ],
  providers: [
    provideIcons({
      lucideArrowDown, lucideArrowUp, lucideBarcode, lucideCopy, lucideImage, lucideMinus, lucidePlus, lucideQrCode, lucideSquare, lucideTrash2, lucideType,
      lucideTextCursorInput, lucideRedo2, lucideUndo2,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './label-designer.html',
  host: { '(document:keydown)': 'historyKey($event)' },
})
export class LabelDesignerPage {
  private readonly api = inject(LabelsApi);
  private readonly barcodes = inject(BarcodesApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly canManage = inject(PermissionService).can(Permissions.Barcodes.Manage);
  protected readonly targets = LABEL_TARGETS;
  protected readonly sizes = LABEL_SIZES;
  protected readonly sheetPresets = SHEET_PRESETS;
  protected readonly symbologies = SYMBOLOGIES;
  protected readonly tokens = CONTENT_TOKENS;
  protected readonly PX = PX_PER_MM;
  protected readonly maxLogo = MAX_LOGO_PERCENT;

  protected readonly id = signal<string | null>(null);
  protected readonly draft = signal<Draft | null>(null);
  private readonly saved = signal<string>('');
  /** The element whose properties show (the last one picked). */
  protected readonly selectedId = signal<string | null>(null);
  /** Everything selected: Ctrl / Shift + click adds, a box drawn on empty canvas selects what it touches. */
  protected readonly selectedIds = signal<string[]>([]);
  protected readonly marqueeBox = signal<Box | null>(null);
  private marquee: Marquee | null = null;
  protected readonly zoom = signal(4);
  protected readonly data = signal<LabelData | null>(null);
  /** Printers in use, for the template's own printer (else the branch's default prints it). */
  protected readonly printers = signal<PrinterProfile[]>([]);
  protected readonly logo = signal<string | null>(null);
  protected readonly logoPercent = signal(16);
  protected readonly loading = signal(true);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  private drag: Drag | null = null;
  private readonly history = new DesignerHistory();
  /** Changes this close together (typing, held arrow keys) are one undo step. */
  private lastChangeAt = 0;
  private dragRecorded = false;
  protected readonly canUndo = signal(false);
  protected readonly canRedo = signal(false);

  protected readonly dirty = computed(() => !!this.draft() && JSON.stringify(this.draft()) !== this.saved());
  protected readonly elements = computed(() => this.draft()?.design.elements ?? []);
  protected readonly selected = computed(() => this.elements().find((e) => e.id === this.selectedId()) ?? null);
  protected readonly sizeKey = computed(() => {
    const d = this.draft();
    return d ? (LABEL_SIZES.some((s) => s.w === d.widthMm && s.h === d.heightMm) ? `${d.widthMm}x${d.heightMm}` : 'custom') : 'custom';
  });
  protected readonly sheetKey = computed(() => {
    const d = this.draft();
    if (!d) return 'custom';
    const s = d.design.sheet;
    return SHEET_PRESETS.find((p) => p.w === d.widthMm && p.h === d.heightMm && p.sheet.columns === s.columns && p.sheet.rows === s.rows)?.key ?? 'custom';
  });
  /** Fields a Field element can show: the standard ones, then this item's colours, sizes and attributes. */
  protected readonly fieldOptions = computed(() => {
    const attrs = Object.keys(this.data()?.fields ?? {}).filter((k) => k.startsWith('attr:')).map((k) => ({ value: k, label: k.slice(5) }));
    const chosen = this.selected()?.field;
    if (chosen?.startsWith('attr:') && !attrs.some((a) => a.value === chosen)) attrs.push({ value: chosen, label: chosen.slice(5) });
    return [...LABEL_FIELDS, ...attrs];
  });

  /** The same checks as the server, shown as the design changes. */
  protected readonly problems = computed(() => {
    const d = this.draft();
    if (!d) return [];
    const out: string[] = [];
    if (!d.name.trim()) out.push('Give the template a name.');
    if (d.widthMm < 10 || d.widthMm > 300 || d.heightMm < 10 || d.heightMm > 300) out.push('A label is 10 to 300 mm wide and high.');
    const s = d.design.sheet;
    if (s.layout === 'Sheet') {
      const across = s.marginLeftMm + s.columns * d.widthMm + (s.columns - 1) * s.gapXMm;
      const down = s.marginTopMm + s.rows * d.heightMm + (s.rows - 1) * s.gapYMm;
      if (across > s.pageWidthMm + 0.01) out.push(`${s.columns} labels across need ${round2(across)} mm; the page is ${s.pageWidthMm} mm wide.`);
      if (down > s.pageHeightMm + 0.01) out.push(`${s.rows} rows need ${round2(down)} mm; the page is ${s.pageHeightMm} mm high.`);
    }
    for (const e of d.design.elements) {
      const name = this.describe(e);
      if (e.x < 0 || e.y < 0 || e.x + e.w > d.widthMm + 0.01 || e.y + e.h > d.heightMm + 0.01) out.push(`${name} sticks out of the label.`);
      if (e.kind === 'Code') {
        if (isSquare(e.symbology ?? 'Code128')) {
          if (Math.min(e.w, e.h) < MIN_SQUARE) out.push(`${name} needs at least ${MIN_SQUARE} × ${MIN_SQUARE} mm to scan.`);
          if ((e.content === 'Link' || e.content === 'Fields') && !e.template?.trim()) out.push(`${name}: type what it holds.`);
        } else if (e.h < MIN_BARS) out.push(`${name}: bars need at least ${MIN_BARS} mm of height.`);
      }
      if (e.kind === 'Text' && !e.text?.trim()) out.push('A text is empty.');
    }
    return [...new Set(out)];
  });

  constructor() {
    void this.init();
    effect(() => {
      const d = this.draft();
      if (d) untracked(() => this.recordChange(JSON.stringify(d)));
    });
  }

  private async init(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    const starter = this.route.snapshot.queryParamMap.get('starter');
    void firstValueFrom(this.api.data()).then((d) => this.data.set(d), () => undefined);
    void firstValueFrom(this.api.printers()).then((p) => this.printers.set(p.filter((x) => x.isActive)), () => undefined);
    void firstValueFrom(this.barcodes.logo()).then((l) => this.logo.set(l?.dataUrl ?? null), () => undefined);
    void firstValueFrom(this.barcodes.settings()).then((s) => this.logoPercent.set(s.qrLogoPercent), () => undefined);
    try {
      if (id) {
        const t = await firstValueFrom(this.api.template(id));
        this.id.set(t.id);
        this.load({ name: t.name, targetType: t.targetType, widthMm: t.widthMm, heightMm: t.heightMm, design: t.design, isDefault: t.isDefault,
          isActive: t.isActive, starterKey: t.starterKey, printerProfileId: t.printerProfileId }, true);
      } else {
        const [s, taken] = await Promise.all([
          starter && starter !== 'blank' ? firstValueFrom(this.api.starters()).then((all) => all.find((x) => x.key === starter)) : Promise.resolve(undefined),
          firstValueFrom(this.api.templates()).then((all) => all.map((t) => t.name), () => [] as string[]),
        ]);
        this.load(
          s
            ? { name: uniqueName(s.name, taken), targetType: s.targetType, widthMm: s.widthMm, heightMm: s.heightMm, design: s.design, isDefault: false, isActive: true, starterKey: s.key, printerProfileId: null }
            : { name: uniqueName('New label', taken), targetType: 'Variant', widthMm: 50, heightMm: 25, design: { sheet: { ...ROLL }, elements: [], thermal: true },
              isDefault: false, isActive: true, starterKey: null, printerProfileId: null },
          false,
        );
      }
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  private load(d: Draft, isSaved: boolean): void {
    // Opening a template starts the history; the copy saving sends back is the same step, not a new one.
    if (this.history.canUndo || this.history.canRedo) this.history.rebase(JSON.stringify(d));
    else this.history.reset(JSON.stringify(d));
    this.draft.set(d);
    this.saved.set(isSaved ? JSON.stringify(d) : '');
    this.fit();
  }

  // ---- zoom -----------------------------------------------------------------------------------------------------
  protected fit(): void {
    const d = this.draft();
    if (!d) return;
    this.zoom.set(round2(clamp(Math.min(640 / (d.widthMm * PX_PER_MM), 420 / (d.heightMm * PX_PER_MM)), 0.5, 8)));
  }

  protected zoomBy(step: number): void {
    this.zoom.update((z) => round2(clamp(z + step, 0.5, 8)));
  }

  // ---- label settings ---------------------------------------------------------------------------------------------
  protected patch(change: Partial<Draft>): void {
    this.draft.update((d) => (d ? { ...d, ...change } : d));
  }

  protected patchDesign(change: Partial<LabelDesign>): void {
    this.draft.update((d) => (d ? { ...d, design: { ...d.design, ...change } } : d));
  }

  protected patchSheet(change: Partial<LabelSheet>): void {
    this.draft.update((d) => (d ? { ...d, design: { ...d.design, sheet: { ...d.design.sheet, ...change } } } : d));
  }

  protected pickSize(key: string): void {
    const size = LABEL_SIZES.find((s) => `${s.w}x${s.h}` === key);
    if (size) this.resizeLabel(size.w, size.h);
  }

  protected pickSheet(key: string): void {
    const p = SHEET_PRESETS.find((s) => s.key === key);
    if (!p) return;
    this.patchSheet({ ...p.sheet, layout: 'Sheet', pageWidthMm: 210, pageHeightMm: 297 });
    this.resizeLabel(p.w, p.h);
  }

  protected setLayout(value: unknown): void {
    const layout = Array.isArray(value) ? value[0] : value;
    if (layout === 'Roll' || layout === 'Sheet') this.patchSheet(layout === 'Roll' ? { ...ROLL } : { layout });
  }

  /** A new label size scales the elements with it, so a design moves between label sizes without falling off. */
  protected resizeLabel(w: number, h: number): void {
    const d = this.draft();
    if (!d || !(w > 0) || !(h > 0)) return;
    const kx = w / d.widthMm;
    const ky = h / d.heightMm;
    const elements = d.design.elements.map((e) => {
      const square = e.kind === 'Code' && isSquare(e.symbology ?? 'Code128');
      const k = Math.min(kx, ky);
      return square
        ? { ...e, x: round2(e.x * kx), y: round2(e.y * ky), w: round2(e.w * k), h: round2(e.h * k) }
        : { ...e, x: round2(e.x * kx), y: round2(e.y * ky), w: round2(e.w * kx), h: round2(e.h * ky) };
    });
    this.draft.set({ ...d, widthMm: w, heightMm: h, design: { ...d.design, elements } });
    this.fit();
  }

  protected num(event: Event): number | null {
    const v = Number((event.target as HTMLInputElement).value);
    return (event.target as HTMLInputElement).value === '' || !Number.isFinite(v) ? null : v;
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  // ---- elements ---------------------------------------------------------------------------------------------------
  protected add(kind: LabelElementKind, square = false): void {
    const d = this.draft();
    if (!d || !this.canManage()) return;
    const W = d.widthMm;
    const H = d.heightMm;
    const side = snap(clamp(Math.min(W, H) * 0.7, MIN_SQUARE, Math.min(W, H)));
    const base = { id: newId(), kind };
    let el: LabelElement;
    switch (kind) {
      case 'Code':
        el = square
          ? { ...base, x: snap((W - side) / 2), y: snap((H - side) / 2), w: side, h: side, symbology: 'QrCode', content: 'Code', logo: !!this.logo() }
          : { ...base, x: snap(W * 0.05), y: snap(H * 0.3), w: snap(W * 0.9), h: snap(clamp(H * 0.45, MIN_BARS, H)), symbology: 'Code128', showText: true, fontPt: 7 };
        break;
      case 'Field':
        el = { ...base, x: snap(W * 0.05), y: snap(H * 0.05), w: snap(W * 0.9), h: snap(clamp(H * 0.2, 3, H)), field: 'name', fontPt: 8, bold: false, align: 'Start', maxLines: 1, shrink: true };
        break;
      case 'Text':
        el = { ...base, x: snap(W * 0.05), y: snap(H * 0.05), w: snap(W * 0.5), h: snap(clamp(H * 0.2, 3, H)), text: 'Text', fontPt: 8, align: 'Start', maxLines: 1, shrink: true };
        break;
      case 'Logo':
        el = { ...base, x: snap(W * 0.05), y: snap(H * 0.05), w: snap(Math.min(W, H) * 0.4), h: snap(Math.min(W, H) * 0.4) };
        break;
      case 'Line':
        el = { ...base, x: snap(W * 0.05), y: snap(H / 2), w: snap(W * 0.9), h: 0, strokeMm: 0.3 };
        break;
      default:
        el = { ...base, x: 1, y: 1, w: W - 2, h: H - 2, strokeMm: 0.3 };
    }
    this.setElements([...d.design.elements, el]);
    this.selectOnly(el.id);
  }

  protected patchEl(id: string, change: Partial<LabelElement>): void {
    const d = this.draft();
    if (!d) return;
    this.setElements(d.design.elements.map((e) => (e.id === id ? this.keepShape({ ...e, ...change }, change) : e)));
  }

  /** A QR or Data Matrix stays square; a logo only on a QR code. */
  private keepShape(e: LabelElement, change: Partial<LabelElement>): LabelElement {
    if (e.kind !== 'Code') return e;
    const sym = e.symbology ?? 'Code128';
    let out = e;
    if (isSquare(sym)) {
      const side = change.h !== undefined && change.w === undefined ? e.h : e.w;
      out = { ...out, w: side, h: side, content: out.content ?? 'Code' };
    } else out = { ...out, content: null };
    if (sym !== 'QrCode' && out.logo) out = { ...out, logo: false };
    return out;
  }

  protected setAlign(id: string, value: unknown): void {
    const align = (Array.isArray(value) ? value[0] : value) as LabelAlign | undefined;
    if (align) this.patchEl(id, { align });
  }

  protected setSymbology(id: string, value: BarcodeSymbology): void {
    const e = this.elements().find((x) => x.id === id);
    if (!e) return;
    const toSquare = isSquare(value) && !isSquare(e.symbology ?? 'Code128');
    const side = snap(Math.max(MIN_SQUARE, Math.min(e.h, e.w)));
    this.patchEl(id, toSquare ? { symbology: value, w: side, h: side } : { symbology: value });
  }

  private setElements(elements: LabelElement[]): void {
    this.patchDesign({ elements });
  }

  protected removeEl(id: string): void {
    this.setElements(this.elements().filter((e) => e.id !== id));
    this.setSelection(this.selectedIds().filter((x) => x !== id));
  }

  /** Removes every selected element (Delete key, or the button when several are selected). */
  protected removeSelected(): void {
    const ids = new Set(this.selectedIds());
    if (!ids.size) return;
    this.setElements(this.elements().filter((e) => !ids.has(e.id)));
    this.selectOnly(null);
  }

  /** Copies of every selected element, 2 mm down and right; the copies become the selection. */
  protected duplicateSelected(): void {
    const d = this.draft();
    const ids = new Set(this.selectedIds());
    if (!d || !ids.size) return;
    const copies = d.design.elements.filter((e) => ids.has(e.id))
      .map((e) => ({ ...e, id: newId(), x: clamp(e.x + 2, 0, d.widthMm - e.w), y: clamp(e.y + 2, 0, d.heightMm - e.h) }));
    this.setElements([...d.design.elements, ...copies]);
    this.setSelection(copies.map((c) => c.id));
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

  /** Ctrl / Shift / ⌘ + click adds an element to the selection, or takes it out. */
  protected toggleSelect(id: string): void {
    const ids = this.selectedIds();
    if (ids.includes(id)) this.setSelection(ids.filter((x) => x !== id));
    else {
      this.selectedIds.set([...ids, id]);
      this.selectedId.set(id);
    }
  }

  protected layerClick(event: MouseEvent, id: string): void {
    if (event.ctrlKey || event.metaKey || event.shiftKey) this.toggleSelect(id);
    else this.selectOnly(id);
  }

  protected selectAll(): void {
    this.setSelection(this.elements().map((e) => e.id));
  }

  protected duplicateEl(id: string): void {
    const e = this.elements().find((x) => x.id === id);
    const d = this.draft();
    if (!e || !d) return;
    const copy = { ...e, id: newId(), x: clamp(e.x + 2, 0, d.widthMm - e.w), y: clamp(e.y + 2, 0, d.heightMm - e.h) };
    this.setElements([...d.design.elements, copy]);
    this.selectOnly(copy.id);
  }

  /** Later elements draw on top. */
  protected moveLayer(id: string, step: number): void {
    const list = [...this.elements()];
    const i = list.findIndex((e) => e.id === id);
    const j = i + step;
    if (i < 0 || j < 0 || j >= list.length) return;
    [list[i], list[j]] = [list[j], list[i]];
    this.setElements(list);
  }

  protected describe(e: LabelElement): string {
    switch (e.kind) {
      case 'Code':
        return isSquare(e.symbology ?? 'Code128') ? (e.symbology === 'QrCode' ? 'QR code' : 'Data Matrix') : 'Barcode';
      case 'Field':
        return fieldLabel(e.field);
      case 'Text':
        return `“${(e.text ?? '').slice(0, 20)}”`;
      default:
        return e.kind;
    }
  }

  protected icon(e: LabelElement): string {
    switch (e.kind) {
      case 'Code':
        return isSquare(e.symbology ?? 'Code128') ? 'lucideQrCode' : 'lucideBarcode';
      case 'Field':
        return 'lucideTextCursorInput';
      case 'Text':
        return 'lucideType';
      case 'Logo':
        return 'lucideImage';
      case 'Line':
        return 'lucideMinus';
      default:
        return 'lucideSquare';
    }
  }

  protected isSquareCode(e: LabelElement): boolean {
    return e.kind === 'Code' && isSquare(e.symbology ?? 'Code128');
  }

  protected addToken(id: string, token: string): void {
    const e = this.elements().find((x) => x.id === id);
    if (e) this.patchEl(id, { template: `${e.template ?? ''}${token}` });
  }

  // ---- canvas: drag, resize, keys -----------------------------------------------------------------------------------
  protected pointerDown(event: PointerEvent, el: LabelElement, mode: 'move' | 'resize'): void {
    event.stopPropagation();
    if (event.button !== 0) return;
    if (mode === 'move' && (event.ctrlKey || event.metaKey || event.shiftKey)) {
      event.preventDefault();
      this.toggleSelect(el.id);
      return;
    }
    if (mode === 'resize' || !this.isSelected(el.id)) this.selectOnly(el.id);
    else this.selectedId.set(el.id);
    if (!this.canManage()) return;
    event.preventDefault();
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    const ids = new Set(this.selectedIds());
    const group = mode === 'move' ? this.elements().filter((e) => ids.has(e.id)) : [el];
    this.drag = { id: el.id, mode, x: event.clientX, y: event.clientY, start: el, group };
  }

  /** Pressing on empty canvas starts a selection box (Ctrl / Shift keeps what is already selected). */
  protected canvasDown(event: PointerEvent, canvas: HTMLElement): void {
    if (event.button !== 0) return;
    const [x, y] = this.toMm(event, canvas);
    const additive = event.ctrlKey || event.metaKey || event.shiftKey;
    this.marquee = { x0: x, y0: y, additive, base: additive ? this.selectedIds() : [], moved: false };
    canvas.setPointerCapture(event.pointerId);
  }

  private toMm(event: PointerEvent, canvas: HTMLElement): [number, number] {
    const r = canvas.getBoundingClientRect();
    const k = PX_PER_MM * this.zoom();
    return [(event.clientX - r.left) / k, (event.clientY - r.top) / k];
  }

  protected pointerMove(event: PointerEvent, canvas: HTMLElement): void {
    const m = this.marquee;
    if (m) {
      const [x, y] = this.toMm(event, canvas);
      const box = boxFrom(m.x0, m.y0, x, y);
      if (!m.moved && box.w < 0.5 && box.h < 0.5) return;
      m.moved = true;
      this.marqueeBox.set(box);
      const hits = hitsInBox(this.elements(), box);
      this.setSelection([...m.base, ...hits.filter((id) => !m.base.includes(id))]);
      return;
    }
    const drag = this.drag;
    const d = this.draft();
    if (!drag || !d) return;
    const k = PX_PER_MM * this.zoom();
    const dx = (event.clientX - drag.x) / k;
    const dy = (event.clientY - drag.y) / k;
    const s = drag.start;
    if (drag.mode === 'move') {
      this.moveGroup(drag.group, dx, dy);
      return;
    }
    if (this.isSquareCode(s)) {
      const side = snap(clamp(s.w + Math.max(dx, dy), MIN_SQUARE, Math.min(d.widthMm - s.x, d.heightMm - s.y)));
      this.patchEl(s.id, { w: side, h: side });
    } else {
      const minH = s.kind === 'Line' ? 0 : 1;
      this.patchEl(s.id, { w: snap(clamp(s.w + dx, 1, d.widthMm - s.x)), h: snap(clamp(s.h + dy, minH, d.heightMm - s.y)) });
    }
  }

  /** Moves elements together from where they started, snapped, and kept on the label. */
  private moveGroup(group: LabelElement[], dx: number, dy: number): void {
    const d = this.draft();
    if (!d || !group.length) return;
    const [mx, my] = clampGroupMove(group, snap(dx), snap(dy), d.widthMm, d.heightMm);
    const starts = new Map(group.map((e) => [e.id, e]));
    this.setElements(d.design.elements.map((e) => {
      const s = starts.get(e.id);
      return s ? { ...e, x: snap(clamp(s.x + mx, 0, d.widthMm - s.w)), y: snap(clamp(s.y + my, 0, d.heightMm - s.h)) } : e;
    }));
  }

  protected pointerUp(): void {
    const m = this.marquee;
    if (m) {
      if (!m.moved && !m.additive) this.selectOnly(null);
      this.marquee = null;
      this.marqueeBox.set(null);
    }
    this.drag = null;
    this.dragRecorded = false;
    this.lastChangeAt = 0;
  }

  // ---- undo / redo ---------------------------------------------------------------------------------------------------
  private recordChange(state: string): void {
    const now = Date.now();
    const merge = this.drag ? this.dragRecorded : now - this.lastChangeAt < 600;
    if (this.history.record(state, merge)) {
      if (this.drag) this.dragRecorded = true;
      this.lastChangeAt = now;
    }
    this.syncHistory();
  }

  protected undoStep(): void {
    this.applyHistory(this.history.undo());
  }

  protected redoStep(): void {
    this.applyHistory(this.history.redo());
  }

  private applyHistory(state: string | null): void {
    if (state === null || !this.canManage()) return;
    const d = JSON.parse(state) as Draft;
    this.lastChangeAt = 0;
    this.draft.set(d);
    this.setSelection(this.selectedIds().filter((id) => d.design.elements.some((e) => e.id === id)));
    this.syncHistory();
  }

  private syncHistory(): void {
    this.canUndo.set(this.history.canUndo);
    this.canRedo.set(this.history.canRedo);
  }

  /** Ctrl+Z undoes, Ctrl+Y or Ctrl+Shift+Z redoes (⌘ on a Mac). A text box keeps its own undo while you type in it. */
  protected historyKey(event: KeyboardEvent): void {
    if (!(event.ctrlKey || event.metaKey) || event.altKey) return;
    const key = event.key.toLowerCase();
    if (key !== 'z' && key !== 'y') return;
    const target = event.target as HTMLElement | null;
    if (target?.closest('input, textarea, [contenteditable=true]')) return;
    if (target?.closest('[role=dialog]')) return;
    event.preventDefault();
    if (key === 'y' || event.shiftKey) this.redoStep();
    else this.undoStep();
  }

  /** Arrows move the chosen element 0.5 mm (Shift: 5 mm); Alt + arrows resize it; Delete removes it. */
  protected keydown(event: KeyboardEvent): void {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'a') {
      event.preventDefault();
      this.selectAll();
      return;
    }
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'd' && this.canManage()) {
      event.preventDefault();
      this.duplicateSelected();
      return;
    }
    const e = this.selected();
    const d = this.draft();
    if (!e || !d || !this.canManage()) return;
    const step = event.shiftKey ? 5 : 0.5;
    const arrows: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
    const move = arrows[event.key];
    if (move) {
      event.preventDefault();
      if (event.altKey) {
        const grow = this.isSquareCode(e) ? move[0] + move[1] : 0;
        this.patchEl(e.id, this.isSquareCode(e)
          ? { w: snap(clamp(e.w + grow, MIN_SQUARE, Math.min(d.widthMm - e.x, d.heightMm - e.y))) }
          : { w: snap(clamp(e.w + move[0], 1, d.widthMm - e.x)), h: snap(clamp(e.h + move[1], e.kind === 'Line' ? 0 : 1, d.heightMm - e.y)) });
      } else {
        const ids = new Set(this.selectedIds());
        this.moveGroup(this.elements().filter((x) => ids.has(x.id)), move[0], move[1]);
      }
    } else if (event.key === 'Delete' || event.key === 'Backspace') {
      event.preventDefault();
      this.removeSelected();
    } else if (event.key === 'Escape') this.selectOnly(null);
  }

  // ---- preview item ------------------------------------------------------------------------------------------------
  protected async previewWith(hit: ProductLookup): Promise<void> {
    try {
      const data = await firstValueFrom(this.api.data(hit.variantId, hit.productUnitId ?? null));
      this.data.set(data);
      if (data) toast.success(`Preview: ${data.title}`);
    } catch (error) {
      toast.error(problemMessage(error));
    }
  }

  // ---- save --------------------------------------------------------------------------------------------------------
  protected undo(): void {
    const saved = this.saved();
    if (saved) this.draft.set(JSON.parse(saved) as Draft);
  }

  protected async save(): Promise<void> {
    const d = this.draft();
    if (!d || this.pending()) return;
    this.error.set(null);
    if (this.problems().length) {
      this.error.set(this.problems()[0]);
      toast.error(`Not saved: ${this.problems()[0]}`);
      return;
    }
    this.pending.set(true);
    try {
      const unreadable = await this.scanProblem(d);
      if (unreadable) {
        this.error.set(unreadable);
        toast.error(`Not saved: ${unreadable}`);
        return;
      }
      const body: SaveLabelTemplate = { ...d, name: d.name.trim() };
      const id = this.id();
      const t = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      this.id.set(t.id);
      this.load({ name: t.name, targetType: t.targetType, widthMm: t.widthMm, heightMm: t.heightMm, design: t.design, isDefault: t.isDefault,
        isActive: t.isActive, starterKey: t.starterKey, printerProfileId: t.printerProfileId }, true);
      toast.success(id ? `${t.name} saved` : `${t.name} created`);
      if (!id) void this.router.navigate(['/app/products/barcodes/templates', t.id], { replaceUrl: true });
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(`Not saved: ${problemMessage(error)}`);
    } finally {
      this.pending.set(false);
    }
  }

  /** Reads every code back as drawn (with the logo); the first that does not scan, in words. */
  private async scanProblem(d: Draft): Promise<string | null> {
    const data = this.data();
    if (!data) return null;
    for (const e of d.design.elements.filter((x) => x.kind === 'Code')) {
      const result = await scanCheck(codeValue(e, data), e.symbology ?? 'Code128', e.logo && e.symbology === 'QrCode' ? this.logo() : null, this.logoPercent());
      if (result === 'unreadable' || result === 'wrong')
        return e.logo ? `The ${this.describe(e)} does not scan with the logo: make the logo smaller (Barcode settings) or the code bigger.`
          : `The ${this.describe(e)} does not scan as ${codeValue(e, data).slice(0, 30)}.`;
    }
    return null;
  }

  protected readonly qrContents: { value: QrContent; label: string }[] = [
    { value: 'Code', label: "The item's code" },
    { value: 'Link', label: 'A link' },
    { value: 'Fields', label: 'Text from fields' },
    { value: 'VCard', label: 'Contact card' },
  ];
  protected readonly aligns: { value: LabelAlign; label: string }[] = [
    { value: 'Start', label: 'Left' },
    { value: 'Center', label: 'Centre' },
    { value: 'End', label: 'Right' },
  ];
}
