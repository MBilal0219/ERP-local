import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, signal, untracked, viewChild } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideFileDown, lucidePlus, lucideRotateCcw, lucideX } from '@ng-icons/lucide';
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
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../core/http/problem';
import { liveRefresh } from '../../../core/live/live-refresh';
import { LiveTopics } from '../../../core/live/live.models';
import { PaperSize, PrintDocumentKind, saveBlob } from '../../../core/print/print.service';
import { ConfirmService } from '../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../shared/components/form-section/form-section';
import { LivePulse } from '../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../shared/components/select/select';
import { LetterheadDesigner, LetterheadLayout } from './letterhead-designer/letterhead-designer';
import {
  COLOR_SWATCHES, designDraft, DesignPreset, DOCUMENT_LABELS, DocumentLayout, Letterhead, LetterheadDraft, letterheadDraft, MAX_SIGNATURES, PAPERS,
  PRESET_INFO, PreviewRequest, PrintDesign, PrintDesignItem, PrintSetting, PrintSettingDraft, settingDraft, PrintSettingsApi, ThermalDesign, WatermarkSetting,
} from './print-settings.api';

type Tab = 'company' | 'design' | PrintDocumentKind;
const TABS: Tab[] = ['company', 'design', 'SaleInvoice', 'Voucher'];
const tabOf = (value: string | null): Tab => (TABS.includes(value as Tab) ? (value as Tab) : 'company');

/** What the preview shows under Company details and Design. */
type PreviewTarget = PrintDocumentKind | 'Blank';

type LetterheadField = keyof LetterheadDraft;

/** The letterhead's fields, in the order they print. */
const LETTERHEAD_FIELDS: { key: LetterheadField; label: string; max: number; hint?: string; urdu?: boolean; ltr?: boolean; wide?: boolean; multi?: boolean }[] = [
  { key: 'printName', label: 'Name on prints', max: 120, hint: 'Empty = the company name.' },
  { key: 'nameUr', label: 'Name in Urdu', max: 120, urdu: true },
  { key: 'tagline', label: 'Tagline', max: 120, hint: 'e.g. Manufacturers of brass fittings', wide: true },
  { key: 'address', label: 'Address', max: 250, wide: true },
  { key: 'phone', label: 'Phone', max: 80, ltr: true },
  { key: 'email', label: 'Email', max: 120, ltr: true },
  { key: 'website', label: 'Website', max: 120, ltr: true },
  { key: 'ntn', label: 'NTN', max: 30, ltr: true },
  { key: 'strn', label: 'STRN (sales tax)', max: 30, ltr: true },
  { key: 'bankDetails', label: 'Bank details', max: 300, wide: true, multi: true, hint: 'Bank, account title, account no, IBAN. Printed on documents that turn the bank box on.' },
];

/** Option sets shown as toggle groups. */
const OPTIONS = {
  radius: [{ value: 'None', label: 'Square' }, { value: 'Small', label: 'Small' }, { value: 'Round', label: 'Round' }],
  border: [{ value: 'None', label: 'None' }, { value: 'Thin', label: 'Thin' }, { value: 'Thick', label: 'Thick' }],
  table: [{ value: 'Grid', label: 'Full grid' }, { value: 'Rows', label: 'Rows only' }, { value: 'Zebra', label: 'Striped' }],
  font: [{ value: 'Sans', label: 'Sans' }, { value: 'Serif', label: 'Serif' }, { value: 'Narrow', label: 'Narrow' }],
  fontSize: [{ value: 'Small', label: 'Small' }, { value: 'Normal', label: 'Normal' }, { value: 'Large', label: 'Large' }],
  header: [{ value: 'Auto', label: 'Ready design' }, { value: 'Custom', label: 'Place it myself' }],
  margins: [{ value: 'Small', label: 'Small' }, { value: 'Normal', label: 'Normal' }, { value: 'Large', label: 'Large' }],
  watermark: [{ value: 'None', label: 'None' }, { value: 'Logo', label: 'Logo' }, { value: 'Text', label: 'Text' }],
  preview: [{ value: 'SaleInvoice', label: 'Invoice' }, { value: 'Voucher', label: 'Voucher' }, { value: 'Blank', label: 'Blank letterhead' }],
} as const;

/**
 * Administration → Print settings (module 01d): the company details on every print, the design (a ready design, colour,
 * corners, table, fonts, the letterhead laid out automatically or placed by hand, thermal sizes) and per document its paper,
 * title, copies, body and footer switches, watermark, terms and signature lines. A live preview on sample data shows the
 * unsaved changes; Save writes them all.
 */
@Component({
  selector: 'app-print-settings-page',
  imports: [
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSliderImports,
    HlmSpinnerImports, HlmSwitchImports, HlmTabsImports, HlmTextareaImports, HlmToggleGroupImports, FormErrorAlert, FormSection, LetterheadDesigner,
    LivePulse, PageHeader, SelectImports,
  ],
  providers: [provideIcons({ lucideCheck, lucideFileDown, lucidePlus, lucideRotateCcw, lucideX })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './print-settings.html',
})
export class PrintSettingsPage {
  private readonly api = inject(PrintSettingsApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly confirm = inject(ConfirmService);

  protected readonly papers = PAPERS;
  protected readonly fields = LETTERHEAD_FIELDS;
  protected readonly labels = DOCUMENT_LABELS;
  protected readonly maxSignatures = MAX_SIGNATURES;
  protected readonly copyOptions = [1, 2, 3];
  protected readonly docKinds: PrintDocumentKind[] = ['SaleInvoice', 'Voucher'];
  protected readonly options = OPTIONS;
  protected readonly swatches = COLOR_SWATCHES;
  protected readonly presetInfo = PRESET_INFO;

  protected readonly tab = signal<Tab>(tabOf(this.route.snapshot.queryParamMap.get('tab')));
  protected readonly previewTarget = signal<PreviewTarget>('SaleInvoice');
  /** True on the document tabs: the preview shows that document. */
  protected readonly onDocument = computed(() => this.tab() === 'SaleInvoice' || this.tab() === 'Voucher');
  protected readonly previewKind = computed<PrintDocumentKind>(() => {
    if (this.onDocument()) return this.tab() as PrintDocumentKind;
    const t = this.previewTarget();
    return t === 'Blank' ? 'SaleInvoice' : t;
  });
  protected readonly previewBlank = computed(() => !this.onDocument() && this.previewTarget() === 'Blank');

  protected readonly letterhead = signal<Letterhead | null>(null);
  protected readonly lhDraft = signal<LetterheadDraft | null>(null);
  protected readonly saved = signal<PrintSetting[]>([]);
  protected readonly drafts = signal<Partial<Record<PrintDocumentKind, PrintSettingDraft>>>({});
  protected readonly designItem = signal<PrintDesignItem | null>(null);
  protected readonly design = signal<PrintDesign | null>(null);
  protected readonly logo = signal<string | null>(null);

  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly downloading = signal(false);
  protected readonly preview = signal<{ html: SafeHtml; paper: PaperSize } | null>(null);
  protected readonly previewError = signal<string | null>(null);
  protected readonly previewBusy = signal(false);

  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');

  protected readonly lhDirty = computed(() => {
    const l = this.letterhead();
    const d = this.lhDraft();
    return !!l && !!d && JSON.stringify(letterheadDraft(l)) !== JSON.stringify(d);
  });
  protected readonly designDirty = computed(() => {
    const i = this.designItem();
    const d = this.design();
    return !!i && !!d && JSON.stringify(i.design) !== JSON.stringify(d);
  });
  protected readonly dirtyKinds = computed(() =>
    this.saved().filter((s) => JSON.stringify(settingDraft(s)) !== JSON.stringify(this.drafts()[s.kind])).map((s) => s.kind));
  protected readonly dirty = computed(() => this.lhDirty() || this.designDirty() || this.dirtyKinds().length > 0);

  protected readonly current = computed(() => {
    const t = this.tab();
    return t === 'SaleInvoice' || t === 'Voucher' ? (this.drafts()[t] ?? null) : null;
  });
  protected readonly currentSaved = computed(() => this.saved().find((s) => s.kind === this.tab()) ?? null);
  /** The ready design the current one started from, as it ships. */
  protected readonly presetDefault = computed(() => {
    const d = this.design();
    return this.designItem()?.presets.find((p) => p.preset === d?.preset) ?? null;
  });
  protected readonly isPresetDefault = computed(() => {
    const p = this.presetDefault();
    return !!p && JSON.stringify(p) === JSON.stringify(this.design());
  });

  protected readonly updatedAt = liveRefresh([LiveTopics.print], () => this.load(!this.dirty()));

  constructor() {
    void this.load(true);
    void firstValueFrom(this.api.logo()).then((l) => this.logo.set(l?.dataUrl ?? null), () => undefined);
    // the live preview: asked a moment after the last change
    let timer: ReturnType<typeof setTimeout> | undefined;
    let asked = 0;
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
    effect(() => {
      const request = this.request();
      if (!request) return;
      clearTimeout(timer);
      timer = setTimeout(() => untracked(async () => {
        const ask = ++asked;
        this.previewBusy.set(true);
        try {
          const doc = await firstValueFrom(this.api.preview(request));
          if (ask !== asked) return;
          this.preview.set({ html: this.sanitizer.bypassSecurityTrustHtml(doc.html), paper: doc.paper });
          this.previewError.set(null);
        } catch (error) {
          if (ask === asked) this.previewError.set(problemMessage(error));
        } finally {
          if (ask === asked) this.previewBusy.set(false);
        }
      }), 350);
    });
  }

  /** The preview's request: only unsaved parts are sent; the server fills in the saved ones. */
  private readonly request = computed<PreviewRequest | null>(() => {
    const kind = this.previewKind();
    const settings = this.drafts()[kind];
    const letterhead = this.lhDraft();
    const design = this.design();
    if (!settings || !letterhead || !design) return null;
    return {
      kind, settings, blank: this.previewBlank(),
      letterhead: this.lhDirty() ? letterhead : null,
      design: this.designDirty() ? design : null,
    };
  });

  protected go(tab: Tab): void {
    this.tab.set(tab);
    void this.router.navigate([], { queryParams: { tab: tab === 'company' ? null : tab }, replaceUrl: true });
  }

  protected setPreviewTarget(value: unknown): void {
    if (typeof value === 'string' && value) this.previewTarget.set(value as PreviewTarget);
  }

  // ---- company details ----
  protected setLetterhead(key: LetterheadField, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.lhDraft.update((d) => (d ? { ...d, [key]: value.trim() ? value : null } : d));
  }

  // ---- design ----
  protected setDesign<K extends keyof PrintDesign>(key: K, value: PrintDesign[K]): void {
    this.design.update((d) => (d ? { ...d, [key]: value } : d));
  }

  /** A toggle group's value (ignores the empty value a second click on the chosen item sends). */
  protected pick<K extends keyof PrintDesign>(key: K, value: unknown): void {
    if (typeof value === 'string' && value) this.setDesign(key, value as PrintDesign[K]);
  }

  protected setColor(event: Event): void {
    const value = (event.target as HTMLInputElement).value.trim();
    if (/^#[0-9a-fA-F]{6}$/.test(value)) this.setDesign('color', value.toUpperCase());
  }

  protected setThermal<K extends keyof ThermalDesign>(key: K, value: number[]): void {
    const v = value[0];
    this.design.update((d) => (d && typeof v === 'number' ? { ...d, thermal: { ...d.thermal, [key]: v } } : d));
  }

  protected setSize(key: 'nameSize' | 'urduSize', value: number[]): void {
    if (typeof value[0] === 'number') this.setDesign(key, value[0]);
  }

  protected setLayout(layout: LetterheadLayout): void {
    this.design.update((d) => (d ? { ...d, elements: layout.elements, headerHeight: layout.headerHeight } : d));
  }

  /** Starts from a ready design. Changes since the last ready design are replaced, so it asks first. */
  protected async applyPreset(preset: DesignPreset): Promise<void> {
    const ready = this.designItem()?.presets.find((p) => p.preset === preset);
    const d = this.design();
    if (!ready || !d) return;
    if (d.preset === preset && this.isPresetDefault()) return;
    if (!this.isPresetDefault()) {
      const ok = await this.confirm.ask({
        title: `Use the ${preset} design?`,
        description: 'Your colour, fonts and letterhead layout change to the ready design. Nothing is saved until you press Save.',
        confirmLabel: `Use ${preset}`,
      });
      if (!ok) return;
    }
    this.design.set(designDraft(ready));
    toast(`${preset} design applied`, { description: 'Save to use it on every print.' });
  }

  /** Back to the ready design as it ships. */
  protected async resetDesign(): Promise<void> {
    const ready = this.presetDefault();
    if (!ready || this.isPresetDefault()) return;
    const ok = await this.confirm.ask({
      title: 'Reset to the default design?',
      description: `Colour, corners, fonts, letterhead layout and receipt sizes go back to the ${ready.preset} design as it ships. Nothing is saved until you press Save.`,
      confirmLabel: 'Reset',
    });
    if (!ok) return;
    this.design.set(designDraft(ready));
    toast('Design reset to default', { description: 'Save to keep it.' });
  }

  // ---- documents ----
  protected set<K extends keyof PrintSettingDraft>(key: K, value: PrintSettingDraft[K]): void {
    const kind = this.tab();
    if (kind !== 'SaleInvoice' && kind !== 'Voucher') return;
    this.drafts.update((all) => (all[kind] ? { ...all, [kind]: { ...all[kind]!, [key]: value } } : all));
  }

  protected setDoc<K extends keyof DocumentLayout>(key: K, value: DocumentLayout[K]): void {
    const layout = this.current()?.layout;
    if (layout) this.set('layout', { ...layout, [key]: value });
  }

  protected pickDoc<K extends 'margins'>(key: K, value: unknown): void {
    if (typeof value === 'string' && value) this.setDoc(key, value as DocumentLayout[K]);
  }

  protected setWatermark<K extends keyof WatermarkSetting>(key: K, value: WatermarkSetting[K]): void {
    const layout = this.current()?.layout;
    if (!layout) return;
    const watermark = { ...layout.watermark, [key]: value };
    // a text watermark starts with a word, so the preview shows something
    if (key === 'kind' && value === 'Text' && !watermark.text) watermark.text = 'PAID';
    this.set('layout', { ...layout, watermark });
  }

  protected pickWatermark(value: unknown): void {
    if (typeof value === 'string' && value) this.setWatermark('kind', value as WatermarkSetting['kind']);
  }

  protected slideWatermark(key: 'opacity' | 'size' | 'angle', value: number[]): void {
    if (typeof value[0] === 'number') this.setWatermark(key, value[0]);
  }

  protected setWatermarkText(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.setWatermark('text', value.trim() ? value : null);
  }

  protected setText(key: 'title' | 'terms' | 'footer', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    this.set(key, value.trim() ? value : null);
  }

  protected setPaper(value: unknown): void {
    if (typeof value === 'string' && value) this.set('paper', value as PaperSize);
  }

  protected setSignature(index: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    const list = [...(this.current()?.signatures ?? [])];
    list[index] = value;
    this.set('signatures', list);
  }

  protected addSignature(): void {
    const list = this.current()?.signatures ?? [];
    if (list.length < MAX_SIGNATURES) this.set('signatures', [...list, '']);
  }

  protected removeSignature(index: number): void {
    this.set('signatures', (this.current()?.signatures ?? []).filter((_, i) => i !== index));
  }

  protected discard(): void {
    const l = this.letterhead();
    if (l) this.lhDraft.set(letterheadDraft(l));
    const i = this.designItem();
    if (i) this.design.set(designDraft(i.design));
    this.drafts.set(Object.fromEntries(this.saved().map((s) => [s.kind, settingDraft(s)])));
    toast('Changes discarded');
  }

  /** Saves the company details, the design and every document that changed. */
  protected async save(): Promise<void> {
    if (this.pending() || !this.dirty()) return;
    this.pending.set(true);
    this.error.set(null);
    try {
      const lh = this.lhDraft();
      if (this.lhDirty() && lh) {
        const saved = await firstValueFrom(this.api.saveLetterhead(lh));
        this.letterhead.set(saved);
        this.lhDraft.set(letterheadDraft(saved));
      }
      const design = this.design();
      if (this.designDirty() && design) {
        const saved = await firstValueFrom(this.api.saveDesign(design));
        this.designItem.set(saved);
        this.design.set(designDraft(saved.design));
      }
      for (const kind of this.dirtyKinds()) {
        const saved = await firstValueFrom(this.api.saveSetting(kind, this.drafts()[kind]!));
        this.saved.update((all) => all.map((s) => (s.kind === kind ? saved : s)));
        this.drafts.update((all) => ({ ...all, [kind]: settingDraft(saved) }));
      }
      toast.success('Print settings saved');
    } catch (error) {
      this.error.set(problemMessage(error));
      toastError(error);
    } finally {
      this.pending.set(false);
    }
  }

  /** The preview as a PDF (a blank letterhead, or the sample document), drawn by the server exactly as documents will be. */
  protected async samplePdf(): Promise<void> {
    const request = this.request();
    if (!request) return;
    this.downloading.set(true);
    try {
      const name = request.blank ? 'letterhead.pdf' : `sample-${request.kind === 'Voucher' ? 'voucher' : 'invoice'}.pdf`;
      saveBlob(await firstValueFrom(this.api.previewPdf(request)), name);
      toast.success(request.blank ? 'Blank letterhead downloaded' : 'Sample PDF downloaded');
    } catch (error) {
      toastError(error);
    } finally {
      this.downloading.set(false);
    }
  }

  /** Fits the paper to the preview's width (the frame runs no script; this page reaches into it, same origin). */
  protected fit(): void {
    const frame = this.frame()?.nativeElement;
    const doc = frame?.contentDocument;
    const copy = doc?.querySelector<HTMLElement>('.copy');
    if (!frame || !doc || !copy) return;
    doc.documentElement.style.zoom = '1';
    const scale = Math.min(1, (frame.clientWidth - 16) / copy.offsetWidth);
    doc.documentElement.style.zoom = String(scale);
  }

  protected paperLabel(value: PaperSize): string {
    return PAPERS.find((p) => p.value === value)?.label ?? value;
  }

  protected isThermal(paper: PaperSize | undefined): boolean {
    return !!paper && paper.startsWith('Thermal');
  }

  private async load(replaceDrafts: boolean): Promise<void> {
    try {
      const [letterhead, settings, design] = await Promise.all([
        firstValueFrom(this.api.letterhead()), firstValueFrom(this.api.settings()), firstValueFrom(this.api.design()),
      ]);
      this.letterhead.set(letterhead);
      this.saved.set(settings);
      this.designItem.set(design);
      if (replaceDrafts || !this.lhDraft()) this.lhDraft.set(letterheadDraft(letterhead));
      if (replaceDrafts || !Object.keys(this.drafts()).length) this.drafts.set(Object.fromEntries(settings.map((s) => [s.kind, settingDraft(s)])));
      if (replaceDrafts || !this.design()) this.design.set(designDraft(design.design));
      this.error.set(null);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
