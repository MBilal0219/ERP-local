import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, signal, untracked, viewChild } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideCopy, lucideFileDown, lucidePencil, lucidePlus, lucideTrash2, lucideX } from '@ng-icons/lucide';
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
import {
  CreateTemplate, DOCUMENT_LABELS, DocumentLayout, Letterhead, LetterheadDraft, letterheadDraft, MAX_SIGNATURES, PAPERS, PreviewRequest, PrintSetting,
  PrintSettingDraft, PrintSettingsApi, PrintTemplateListItem, settingDraft, WatermarkSetting,
} from './print-settings.api';
import { CanvasDocType, CanvasMeta, DOC_LABELS, FORMATS, PageFormat, PageOrientation } from './template-designer/canvas.model';
import { TemplateThumb } from './template-thumb';

type Tab = 'company' | 'templates' | PrintDocumentKind;
const TABS: Tab[] = ['company', 'templates', 'SaleInvoice', 'Voucher'];
const tabOf = (value: string | null): Tab => (TABS.includes(value as Tab) ? (value as Tab) : 'company');

/** What the preview shows under Company details and Templates. */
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
  margins: [{ value: 'Small', label: 'Small' }, { value: 'Normal', label: 'Normal' }, { value: 'Large', label: 'Large' }],
  watermark: [{ value: 'None', label: 'None' }, { value: 'Logo', label: 'Logo' }, { value: 'Text', label: 'Text' }],
  preview: [{ value: 'SaleInvoice', label: 'Invoice' }, { value: 'Voucher', label: 'Voucher' }, { value: 'Blank', label: 'Blank letterhead' }],
} as const;

/**
 * Administration → Print settings (module 01d): the company details on every print, the print templates (each designed on
 * the page in the template designer) and per document its template, paper, title, copies, body and footer switches,
 * watermark, terms and signature lines. A live preview on sample data shows the unsaved changes; Save writes them all.
 */
@Component({
  selector: 'app-print-settings-page',
  imports: [
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSliderImports,
    HlmSpinnerImports, HlmSwitchImports, HlmTabsImports, HlmTextareaImports, HlmToggleGroupImports, FormErrorAlert, FormSection, LivePulse,
    PageHeader, SelectImports, TemplateThumb,
  ],
  providers: [provideIcons({ lucideCheck, lucideCopy, lucideFileDown, lucidePencil, lucidePlus, lucideTrash2, lucideX })],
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
  protected readonly formats = FORMATS;
  protected readonly docLabels = DOC_LABELS;
  protected readonly docTypes: CanvasDocType[] = ['SaleInvoice', 'Voucher', 'Letterhead'];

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
  protected readonly templates = signal<PrintTemplateListItem[]>([]);
  protected readonly meta = signal<CanvasMeta | null>(null);
  /** The new-template form: its name, what it starts from (a ready design, or `copy:<id>`) and its page. */
  protected readonly newName = signal('');
  protected readonly newFrom = signal<string>('SalesInvoice');
  protected readonly newFormat = signal<PageFormat>('A4');
  protected readonly newOrientation = signal<PageOrientation>('Portrait');
  protected readonly newWidth = signal(100);
  protected readonly newHeight = signal(150);
  protected readonly newDoc = signal<CanvasDocType>('SaleInvoice');
  protected readonly creating = signal(false);
  /** The template being renamed in the list, and the name typed. */
  protected readonly renaming = signal<{ id: string; name: string } | null>(null);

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
  protected readonly dirtyKinds = computed(() =>
    this.saved().filter((s) => JSON.stringify(settingDraft(s)) !== JSON.stringify(this.drafts()[s.kind])).map((s) => s.kind));
  protected readonly dirty = computed(() => this.lhDirty() || this.dirtyKinds().length > 0);

  protected readonly current = computed(() => {
    const t = this.tab();
    return t === 'SaleInvoice' || t === 'Voucher' ? (this.drafts()[t] ?? null) : null;
  });
  protected readonly currentSaved = computed(() => this.saved().find((s) => s.kind === this.tab()) ?? null);
  protected readonly updatedAt = liveRefresh([LiveTopics.print], () => this.load(!this.dirty()));

  constructor() {
    void this.load(true);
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
    if (!settings || !letterhead) return null;
    return { kind, settings, blank: this.previewBlank(), letterhead: this.lhDirty() ? letterhead : null };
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

  // ---- templates ----
  protected templateName(id: string | null): string {
    return id ? (this.templates().find((t) => t.id === id)?.name ?? 'Template') : 'None';
  }

  /** Templates a document can take: made for it, or a letterhead. */
  protected templatesFor(kind: PrintDocumentKind): PrintTemplateListItem[] {
    return this.templates().filter((t) => t.doc === kind || t.doc === 'Letterhead');
  }

  protected formatLabel(value: PageFormat): string {
    return FORMATS.find((f) => f.value === value)?.label ?? value;
  }

  protected pickFormat(value: unknown): void {
    if (typeof value === 'string' && value) this.newFormat.set(value as PageFormat);
  }

  protected pickOrientation(value: unknown): void {
    if (value === 'Portrait' || value === 'Landscape') this.newOrientation.set(value);
  }

  protected pickDocType(value: unknown): void {
    if (typeof value === 'string' && value) this.newDoc.set(value as CanvasDocType);
  }

  protected numberFrom(event: Event): number {
    return Number((event.target as HTMLInputElement).value) || 0;
  }

  protected setNewFrom(value: unknown): void {
    if (typeof value === 'string' && value) this.newFrom.set(value);
  }

  /** Makes a template from a ready design or a copy, then opens it in the designer. */
  protected async createTemplate(): Promise<void> {
    const name = this.newName().trim();
    if (!name || this.creating()) return;
    const from = this.newFrom();
    this.creating.set(true);
    try {
      const body: CreateTemplate = from.startsWith('copy:')
        ? { name, copyOf: from.slice(5) }
        : {
            name, starter: from, format: this.newFormat(), orientation: this.newOrientation(), doc: from === 'Blank' ? this.newDoc() : null,
            width: this.newFormat() === 'Custom' ? this.newWidth() : null, height: this.newFormat() === 'Custom' ? this.newHeight() : null,
          };
      const created = await firstValueFrom(this.api.createTemplate(body));
      toast.success(`Template "${created.name}" created`, { description: 'Design it on the page, then save.' });
      this.newName.set('');
      await this.router.navigate(['/app/settings/print/templates', created.id]);
    } catch (error) {
      toastError(error);
    } finally {
      this.creating.set(false);
    }
  }

  /** A copy beside the original, named "… copy" (a number added when that is taken). */
  protected async duplicate(t: PrintTemplateListItem): Promise<void> {
    const taken = new Set(this.templates().map((x) => x.name.toLowerCase()));
    let name = `${t.name} copy`.slice(0, 60);
    for (let i = 2; taken.has(name.toLowerCase()); i++) name = `${t.name} copy ${i}`.slice(0, 60);
    try {
      const created = await firstValueFrom(this.api.createTemplate({ name, copyOf: t.id }));
      this.templates.set(await firstValueFrom(this.api.templates()));
      toast.success(`Template "${created.name}" created`, { description: `A copy of "${t.name}".` });
    } catch (error) {
      toastError(error);
    }
  }

  protected async rename(): Promise<void> {
    const r = this.renaming();
    const name = r?.name.trim();
    if (!r || !name) return;
    const old = this.templates().find((t) => t.id === r.id);
    if (old?.name === name) {
      this.renaming.set(null);
      return;
    }
    try {
      const t = await firstValueFrom(this.api.template(r.id));
      await firstValueFrom(this.api.saveTemplate(r.id, { name, design: t.design }));
      this.templates.update((all) => all.map((x) => (x.id === r.id ? { ...x, name } : x)).sort((a, b) => a.name.localeCompare(b.name)));
      this.renaming.set(null);
      toast.success(`Template renamed to "${name}"`);
    } catch (error) {
      toastError(error);
    }
  }

  protected async deleteTemplate(t: PrintTemplateListItem): Promise<void> {
    if (t.usedBy.length) {
      toast.error(`"${t.name}" is in use`, { description: `${t.usedBy.map((k) => this.labels[k]).join(' and ')} print with it. Choose another template there first.` });
      return;
    }
    const ok = await this.confirm.ask({
      title: `Delete the template "${t.name}"?`, description: 'Its design is removed. No document prints with it.', confirmLabel: 'Delete', destructive: true,
    });
    if (!ok) return;
    try {
      await firstValueFrom(this.api.deleteTemplate(t.id));
      this.templates.update((all) => all.filter((x) => x.id !== t.id));
      toast.success(`Template "${t.name}" deleted`);
    } catch (error) {
      toastError(error);
    }
  }

  protected setTemplate(value: unknown): void {
    this.set('templateId', typeof value === 'string' && value ? value : null);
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
      const [letterhead, settings, templates, meta] = await Promise.all([
        firstValueFrom(this.api.letterhead()), firstValueFrom(this.api.settings()), firstValueFrom(this.api.templates()),
        firstValueFrom(this.api.meta()),
      ]);
      this.letterhead.set(letterhead);
      this.saved.set(settings);
      this.templates.set(templates);
      this.meta.set(meta);
      if (replaceDrafts || !this.lhDraft()) this.lhDraft.set(letterheadDraft(letterhead));
      if (replaceDrafts || !Object.keys(this.drafts()).length) this.drafts.set(Object.fromEntries(settings.map((s) => [s.kind, settingDraft(s)])));
      this.error.set(null);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
