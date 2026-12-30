import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, HostListener, inject, signal } from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBarcode, lucideBraces, lucideFileDown, lucideHash, lucideImage, lucideLanguages, lucideMinus, lucideQrCode, lucideRedo2, lucideSquare,
  lucideType, lucideUndo2,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSliderImports } from '@spartan-ng/helm/slider';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { saveBlob } from '../../../../core/print/print.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { DesignerHistory } from '../../../products/pages/label-designer/designer-history';
import { BandCanvas, BandChange, BandDrop } from '../designer/band-canvas';
import { ElementPatch, ElementProps, FieldChoice } from '../designer/element-props';
import { Letterhead, LetterheadDetails, letterheadDetails, ReportsApi } from '../reports.api';
import {
  DRAG_TYPE, DragPayload, element as makeElement, fieldLabel, fromPalette, LETTERHEAD_WIDTH, LetterheadDesign, newId, PaletteKind, PALETTE,
  ReportBand, ReportElement, ReportMeta, round, Watermark,
} from '../reports.model';

type Part = 'header' | 'footer';

/** The company's details, in the order they print. */
const DETAILS: { key: keyof LetterheadDetails; label: string; max: number; hint?: string; urdu?: boolean; ltr?: boolean; wide?: boolean; multi?: boolean }[] = [
  { key: 'printName', label: 'Name on prints', max: 120, hint: 'Empty = the company name.', wide: true },
  { key: 'nameUr', label: 'Name in Urdu', max: 120, urdu: true, wide: true },
  { key: 'tagline', label: 'Tagline', max: 120, wide: true },
  { key: 'address', label: 'Address', max: 250, wide: true },
  { key: 'phone', label: 'Phone', max: 80, ltr: true },
  { key: 'email', label: 'Email', max: 120, ltr: true },
  { key: 'website', label: 'Website', max: 120, ltr: true },
  { key: 'ntn', label: 'NTN', max: 30, ltr: true },
  { key: 'strn', label: 'STRN (sales tax)', max: 30, ltr: true },
  { key: 'bankDetails', label: 'Bank details', max: 300, wide: true, multi: true },
];

/** Things the letterhead can hold (no lists here, and page numbers belong to the reports). */
const LETTERHEAD_PALETTE = PALETTE.filter((p) => p.kind !== 'PageNumber' && p.kind !== 'Barcode');

/**
 * Reports & print → Letterhead: the company's details, and the letterhead designed once on A4 width — the header on the
 * first page, the footer on every page, and the watermark (a word or the logo). Every A4 / A5 template can switch it on;
 * on A5 it is scaled to fit, on receipts it is left out. Edit places things on the two bands; Preview draws a blank A4
 * (or A5) page with it, as a PDF.
 */
@Component({
  selector: 'app-letterhead-editor',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSliderImports, HlmSpinnerImports,
    HlmTextareaImports, HlmToggleGroupImports, HlmTooltipImports, FormErrorAlert, FormSection, BandCanvas, ElementProps,
  ],
  providers: [
    provideIcons({
      lucideBarcode, lucideBraces, lucideFileDown, lucideHash, lucideImage, lucideLanguages, lucideMinus, lucideQrCode, lucideRedo2, lucideSquare,
      lucideType, lucideUndo2,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-3' },
  templateUrl: './letterhead-editor.html',
})
export class LetterheadEditor {
  private readonly api = inject(ReportsApi);
  private readonly sanitizer = inject(DomSanitizer);

  protected readonly details = DETAILS;
  protected readonly palette = LETTERHEAD_PALETTE;
  protected readonly width = LETTERHEAD_WIDTH;

  protected readonly meta = signal<ReportMeta | null>(null);
  protected readonly saved = signal<Letterhead | null>(null);
  protected readonly info = signal<LetterheadDetails | null>(null);
  protected readonly design = signal<LetterheadDesign | null>(null);
  protected readonly part = signal<Part | null>(null);
  protected readonly elementId = signal<string | null>(null);
  protected readonly mode = signal<'edit' | 'preview'>('edit');
  protected readonly paper = signal<'A4' | 'A5' | 'B5'>('A4');
  protected readonly zoom = signal(3.4);
  protected readonly error = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly downloading = signal(false);
  protected readonly pdfUrl = signal<SafeResourceUrl | null>(null);
  protected readonly previewBusy = signal(false);
  private objectUrl: string | null = null;

  private readonly history = new DesignerHistory();
  protected readonly canUndo = signal(false);
  protected readonly canRedo = signal(false);

  protected readonly dirty = computed(() => {
    const s = this.saved();
    return !!s && JSON.stringify({ info: this.info(), design: this.design() }) !== JSON.stringify({ info: letterheadDetails(s), design: s.design });
  });

  protected readonly fields = computed<FieldChoice[]>(() => (this.meta()?.company ?? []).map((f) => ({ ...f, group: 'Company' })));

  protected readonly selected = computed<ReportElement | null>(() => {
    const d = this.design();
    const p = this.part();
    const id = this.elementId();
    return d && p && id ? (d[p].elements.find((e) => e.id === id) ?? null) : null;
  });

  protected readonly describe = computed(() => {
    const m = this.meta();
    const name = (key: string) => `[${fieldLabel(m, '', key)}]`;
    return (e: ReportElement): string =>
      e.type === 'Field' ? `${e.prefix ?? ''}${name(e.field ?? '')}${e.suffix ?? ''}` : (e.text ?? '').replace(/\{\{\s*([\w.]+)(\|[^}]*)?\s*\}\}/g, (_, k: string) => name(k));
  });

  protected readonly bandChoices = [{ key: 'header', label: 'Header (first page)' }, { key: 'footer', label: 'Footer (every page)' }];

  constructor() {
    void this.load();
    inject(DestroyRef).onDestroy(() => this.revoke());
  }

  private async load(): Promise<void> {
    try {
      const [l, meta] = await Promise.all([firstValueFrom(this.api.letterhead()), firstValueFrom(this.api.meta())]);
      this.meta.set(meta);
      this.take(l);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private take(l: Letterhead): void {
    this.saved.set(l);
    this.info.set(letterheadDetails(l));
    this.design.set(l.design);
    this.history.reset(JSON.stringify(l.design));
    this.syncHistory();
  }

  // ---- details ----

  protected setDetail(key: keyof LetterheadDetails, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.info.update((d) => (d ? { ...d, [key]: value.trim() ? value : null } : d));
  }

  // ---- design ----

  private commit(design: LetterheadDesign, merge = false): void {
    this.design.set(design);
    if (this.history.record(JSON.stringify(design), merge)) this.syncHistory();
  }

  protected undo(): void {
    const s = this.history.undo();
    if (s) this.restore(s);
  }

  protected redo(): void {
    const s = this.history.redo();
    if (s) this.restore(s);
  }

  private restore(json: string): void {
    this.design.set(JSON.parse(json) as LetterheadDesign);
    if (this.elementId() && !this.selected()) this.elementId.set(null);
    this.syncHistory();
  }

  private syncHistory(): void {
    this.canUndo.set(this.history.canUndo);
    this.canRedo.set(this.history.canRedo);
  }

  protected select(part: Part, id: string | null): void {
    this.part.set(part);
    this.elementId.set(id);
  }

  protected changeBand(part: Part, change: BandChange): void {
    const d = this.design();
    if (d) this.commit({ ...d, [part]: change.band }, change.merge);
  }

  protected setHeight(part: Part, event: Event): void {
    const d = this.design();
    const v = Number((event.target as HTMLInputElement).value);
    if (!d || !Number.isFinite(v)) return;
    const band = d[part];
    const min = Math.max(0, ...band.elements.map((e) => e.y + (e.type === 'Line' && !e.vertical ? 0.5 : e.h)));
    this.commit({ ...d, [part]: { ...band, height: round(Math.min(120, Math.max(min, v))) } });
  }

  protected dragStart(event: DragEvent, p: DragPayload): void {
    event.dataTransfer?.setData(DRAG_TYPE, JSON.stringify(p));
    event.dataTransfer?.setData('text/plain', 'field' in p ? p.field : p.kind);
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'copy';
  }

  protected drop(part: Part, d: BandDrop): void {
    this.place(part, this.build(d.payload, d.x, d.y));
  }

  protected add(p: DragPayload): void {
    const d = this.design();
    if (!d) return;
    const part = this.part() ?? 'header';
    const band = d[part];
    this.place(part, this.build(p, 0, round(band.elements.length ? band.height : 1)));
  }

  private build(p: DragPayload, x: number, y: number): ReportElement {
    if ('kind' in p) return fromPalette(p.kind as PaletteKind, x, y, this.width, p.kind === 'Field' ? 'company.name' : null);
    const urdu = /nameUr$/i.test(p.field);
    return makeElement('Field', Math.min(x, this.width - 60), y, 60, urdu ? 9 : 5, { field: p.field, ...(urdu ? { font: 'Urdu' as const, dir: 'Rtl' as const, align: 'Right' as const, size: 13 } : {}) });
  }

  private place(part: Part, e: ReportElement): void {
    const d = this.design();
    if (!d) return;
    const band: ReportBand = d[part];
    const bottom = e.y + (e.type === 'Line' && !e.vertical ? 0.5 : e.h);
    this.commit({ ...d, [part]: { ...band, height: Math.max(band.height, round(bottom)), elements: [...band.elements, e] } });
    this.select(part, e.id);
  }

  protected patch(p: ElementPatch): void {
    const d = this.design();
    const part = this.part();
    const id = this.elementId();
    if (!d || !part || !id) return;
    const band = d[part];
    const elements = band.elements.map((e) => (e.id === id ? { ...e, ...p.changes } : e));
    const e = elements.find((x) => x.id === id)!;
    this.commit({ ...d, [part]: { ...band, height: Math.max(band.height, round(e.y + e.h)), elements } }, p.merge);
  }

  protected move(to: unknown): void {
    const d = this.design();
    const from = this.part();
    const e = this.selected();
    if ((to !== 'header' && to !== 'footer') || !d || !from || !e || to === from) return;
    const target = d[to];
    const moved = { ...e, y: Math.max(0, round(Math.min(e.y, Math.max(0, target.height - e.h)))) };
    this.commit({
      ...d,
      [from]: { ...d[from], elements: d[from].elements.filter((x) => x.id !== e.id) },
      [to]: { ...target, height: Math.max(target.height, round(moved.y + moved.h)), elements: [...target.elements, moved] },
    });
    this.select(to, e.id);
  }

  protected remove(): void {
    const d = this.design();
    const part = this.part();
    const id = this.elementId();
    if (!d || !part || !id) return;
    this.commit({ ...d, [part]: { ...d[part], elements: d[part].elements.filter((e) => e.id !== id) } });
    this.elementId.set(null);
  }

  protected duplicate(): void {
    const e = this.selected();
    const part = this.part();
    if (e && part) this.place(part, { ...e, id: newId('e'), x: round(Math.min(e.x + 3, this.width - e.w)), y: round(e.y + 3) });
  }

  // ---- watermark ----

  protected setWatermark<K extends keyof Watermark>(key: K, value: Watermark[K], merge = false): void {
    const d = this.design();
    if (!d) return;
    const w = { ...d.watermark, [key]: value };
    if (key === 'kind' && value === 'Text' && !w.text) w.text = 'PAID';
    this.commit({ ...d, watermark: w }, merge);
  }

  protected pickWatermark(value: unknown): void {
    if (value === 'None' || value === 'Text' || value === 'Logo') this.setWatermark('kind', value);
  }

  protected slide(key: 'opacity' | 'size' | 'angle', value: number[]): void {
    if (typeof value[0] === 'number') this.setWatermark(key, value[0], true);
  }

  protected watermarkText(event: Event): void {
    const v = (event.target as HTMLInputElement).value.trim();
    this.setWatermark('text', v ? v.slice(0, 40) : null, true);
  }

  // ---- preview, save ----

  protected async setMode(value: unknown): Promise<void> {
    if (value !== 'edit' && value !== 'preview') return;
    this.mode.set(value);
    if (value === 'preview') await this.drawPreview();
  }

  protected async setPaper(value: unknown): Promise<void> {
    if (value !== 'A4' && value !== 'A5' && value !== 'B5') return;
    this.paper.set(value);
    if (this.mode() === 'preview') await this.drawPreview();
  }

  private body() {
    const info = this.info();
    const design = this.design();
    return info && design ? { design, company: { ...info, design: null }, paper: this.paper() } : null;
  }

  private async drawPreview(): Promise<void> {
    const body = this.body();
    if (!body) return;
    this.previewBusy.set(true);
    try {
      const blob = await firstValueFrom(this.api.letterheadPdf(body));
      this.revoke();
      this.objectUrl = URL.createObjectURL(blob);
      this.pdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.objectUrl + '#toolbar=0&view=FitH'));
    } catch (error) {
      toastError(error);
    } finally {
      this.previewBusy.set(false);
    }
  }

  private revoke(): void {
    if (this.objectUrl) URL.revokeObjectURL(this.objectUrl);
    this.objectUrl = null;
  }

  protected async download(): Promise<void> {
    const body = this.body();
    if (!body) return;
    this.downloading.set(true);
    try {
      saveBlob(await firstValueFrom(this.api.letterheadPdf(body)), `letterhead-${body.paper}.pdf`);
      toast.success('Letterhead PDF downloaded', { description: 'A blank page to print letters on.' });
    } catch (error) {
      toastError(error);
    } finally {
      this.downloading.set(false);
    }
  }

  protected discard(): void {
    const s = this.saved();
    if (s) this.take(s);
    this.elementId.set(null);
    toast('Changes discarded');
  }

  protected async save(): Promise<void> {
    const info = this.info();
    const design = this.design();
    if (!info || !design || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      const l = await firstValueFrom(this.api.saveLetterhead({ ...info, design }));
      this.saved.set(l);
      this.info.set(letterheadDetails(l));
      this.design.set(l.design);
      this.history.rebase(JSON.stringify(l.design));
      toast.success('Letterhead saved', { description: 'Every A4 / A5 template with the letterhead on prints it.' });
    } catch (error) {
      this.error.set(problemMessage(error));
      toastError(error);
    } finally {
      this.saving.set(false);
    }
  }

  @HostListener('window:keydown', ['$event'])
  protected key(ev: KeyboardEvent): void {
    const target = ev.target as HTMLElement | null;
    if (!target) return;
    const typing = /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName) || target.isContentEditable || target.getAttribute('role') === 'combobox';
    const ctrl = ev.ctrlKey || ev.metaKey;
    if (typing || this.mode() !== 'edit') return;
    if (ctrl && ev.key.toLowerCase() === 'z') {
      ev.preventDefault();
      if (ev.shiftKey) this.redo();
      else this.undo();
      return;
    }
    if (ctrl && ev.key.toLowerCase() === 'y') {
      ev.preventDefault();
      this.redo();
      return;
    }
    const e = this.selected();
    if (!e) return;
    if (ev.key === 'Delete' || ev.key === 'Backspace') {
      ev.preventDefault();
      this.remove();
    } else if (ctrl && ev.key.toLowerCase() === 'd') {
      ev.preventDefault();
      this.duplicate();
    } else if (ev.key === 'Escape') {
      this.elementId.set(null);
    } else if (ev.key.startsWith('Arrow')) {
      ev.preventDefault();
      const step = ev.shiftKey ? 5 : 0.5;
      const dx = ev.key === 'ArrowLeft' ? -step : ev.key === 'ArrowRight' ? step : 0;
      const dy = ev.key === 'ArrowUp' ? -step : ev.key === 'ArrowDown' ? step : 0;
      this.patch({ changes: { x: round(Math.min(Math.max(0, e.x + dx), this.width - e.w)), y: round(Math.max(0, e.y + dy)) }, merge: ev.repeat });
    }
  }
}
