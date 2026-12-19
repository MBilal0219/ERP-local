import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, signal, untracked, viewChild } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFileDown, lucidePlus, lucideX } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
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
import { FormErrorAlert } from '../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../shared/components/form-section/form-section';
import { LivePulse } from '../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../shared/components/select/select';
import {
  DOCUMENT_LABELS, Letterhead, LetterheadDraft, letterheadDraft, MAX_SIGNATURES, PAPERS, PrintSetting, PrintSettingDraft, settingDraft,
  PrintSettingsApi,
} from './print-settings.api';

type Tab = 'letterhead' | PrintDocumentKind;
const TABS: Tab[] = ['letterhead', 'SaleInvoice', 'Voucher'];
const tabOf = (value: string | null): Tab => (TABS.includes(value as Tab) ? (value as Tab) : 'letterhead');

type LetterheadField = keyof LetterheadDraft;

/** The letterhead's fields, in the order they print. */
const LETTERHEAD_FIELDS: { key: LetterheadField; label: string; max: number; hint?: string; urdu?: boolean; ltr?: boolean; wide?: boolean }[] = [
  { key: 'printName', label: 'Name on prints', max: 120, hint: 'Empty = the company name.' },
  { key: 'nameUr', label: 'Name in Urdu', max: 120, urdu: true },
  { key: 'tagline', label: 'Tagline', max: 120, hint: 'e.g. Manufacturers of brass fittings', wide: true },
  { key: 'address', label: 'Address', max: 250, wide: true },
  { key: 'phone', label: 'Phone', max: 80, ltr: true },
  { key: 'email', label: 'Email', max: 120, ltr: true },
  { key: 'website', label: 'Website', max: 120, ltr: true },
  { key: 'ntn', label: 'NTN', max: 30, ltr: true },
  { key: 'strn', label: 'STRN (sales tax)', max: 30, ltr: true },
];

/**
 * Administration → Print settings (module 01d): the letterhead every document prints, and per document its paper,
 * title, copies, terms and signature lines. A live preview on sample data shows the unsaved changes; Save writes them all.
 */
@Component({
  selector: 'app-print-settings-page',
  imports: [
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports,
    HlmSwitchImports, HlmTabsImports, HlmTextareaImports, HlmToggleGroupImports, FormErrorAlert, FormSection, LivePulse, PageHeader, SelectImports,
  ],
  providers: [provideIcons({ lucideFileDown, lucidePlus, lucideX })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './print-settings.html',
})
export class PrintSettingsPage {
  private readonly api = inject(PrintSettingsApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly sanitizer = inject(DomSanitizer);

  protected readonly papers = PAPERS;
  protected readonly fields = LETTERHEAD_FIELDS;
  protected readonly labels = DOCUMENT_LABELS;
  protected readonly maxSignatures = MAX_SIGNATURES;
  protected readonly copyOptions = [1, 2, 3];

  protected readonly tab = signal<Tab>(tabOf(this.route.snapshot.queryParamMap.get('tab')));
  /** The document the preview shows: the open tab's, or the sales invoice under Letterhead. */
  protected readonly previewKind = computed<PrintDocumentKind>(() => (this.tab() === 'letterhead' ? 'SaleInvoice' : (this.tab() as PrintDocumentKind)));

  protected readonly letterhead = signal<Letterhead | null>(null);
  protected readonly lhDraft = signal<LetterheadDraft | null>(null);
  protected readonly saved = signal<PrintSetting[]>([]);
  protected readonly drafts = signal<Partial<Record<PrintDocumentKind, PrintSettingDraft>>>({});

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
    return t === 'letterhead' ? null : (this.drafts()[t] ?? null);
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
      const kind = this.previewKind();
      const settings = this.drafts()[kind];
      const letterhead = this.lhDraft();
      if (!settings || !letterhead) return;
      clearTimeout(timer);
      timer = setTimeout(() => untracked(async () => {
        const ask = ++asked;
        this.previewBusy.set(true);
        try {
          const doc = await firstValueFrom(this.api.preview(kind, settings, this.lhDirty() ? letterhead : null));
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

  protected go(tab: Tab): void {
    this.tab.set(tab);
    void this.router.navigate([], { queryParams: { tab: tab === 'letterhead' ? null : tab }, replaceUrl: true });
  }

  protected setLetterhead(key: LetterheadField, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.lhDraft.update((d) => (d ? { ...d, [key]: value.trim() ? value : null } : d));
  }

  protected set<K extends keyof PrintSettingDraft>(key: K, value: PrintSettingDraft[K]): void {
    const kind = this.tab();
    if (kind === 'letterhead') return;
    this.drafts.update((all) => (all[kind] ? { ...all, [kind]: { ...all[kind]!, [key]: value } } : all));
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

  /** Saves the letterhead and every document that changed. */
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

  /** The preview as a PDF, drawn by the server exactly as documents will be. */
  protected async samplePdf(): Promise<void> {
    const kind = this.previewKind();
    const settings = this.drafts()[kind];
    if (!settings) return;
    this.downloading.set(true);
    try {
      saveBlob(await firstValueFrom(this.api.previewPdf(kind, settings, this.lhDirty() ? this.lhDraft() : null)), `sample-${kind === 'Voucher' ? 'voucher' : 'invoice'}.pdf`);
      toast.success('Sample PDF downloaded');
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

  private async load(replaceDrafts: boolean): Promise<void> {
    try {
      const [letterhead, settings] = await Promise.all([firstValueFrom(this.api.letterhead()), firstValueFrom(this.api.settings())]);
      this.letterhead.set(letterhead);
      this.saved.set(settings);
      if (replaceDrafts || !this.lhDraft()) this.lhDraft.set(letterheadDraft(letterhead));
      if (replaceDrafts || !Object.keys(this.drafts()).length) this.drafts.set(Object.fromEntries(settings.map((s) => [s.kind, settingDraft(s)])));
      this.error.set(null);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
