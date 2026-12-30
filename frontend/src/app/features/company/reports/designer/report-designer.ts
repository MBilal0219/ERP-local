import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, HostListener, inject, signal, untracked, viewChild } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowLeft, lucideBarcode, lucideBraces, lucideFileDown, lucideHash, lucideImage, lucideLanguages, lucideMinus, lucidePlus, lucideQrCode,
  lucideRedo2, lucideSearch, lucideSquare, lucideStar, lucideTrash2, lucideType, lucideUndo2, lucideX, lucideZoomIn, lucideZoomOut,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSeparatorImports } from '@spartan-ng/helm/separator';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { PaperSize, saveBlob } from '../../../../core/print/print.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { SelectImports } from '../../../../shared/components/select/select';
import { DesignerHistory } from '../../../products/pages/label-designer/designer-history';
import { ReportsApi, SampleSize } from '../reports.api';
import {
  alignFor, bandOf, bandsOf, contentWidth, DATE_PARTS, DRAG_TYPE, DragPayload, emptyBand, fieldLabel, fieldType, fitTemplate, fromPalette,
  isEmptyTemplate, isRowBand, isThermal, listOfBand, newId, PageOrientation, PaletteKind, PALETTE, PAPERS, paperLabel, ReportBand, ReportElement,
  ReportGroup, ReportMeta, ReportPack, ReportSection, ReportTemplate, round, THEMES, withBand, element as makeElement,
} from '../reports.model';
import { BandCanvas, BandChange, BandDrop } from './band-canvas';
import { ColorField } from './color-field';
import { ElementPatch, ElementProps, FieldChoice } from './element-props';

const MAX_TEMPLATES = 8;
const MAX_SECTIONS = 3;
const MAX_GROUPS = 2;
const MAX_PROMPTS = 10;
const ZOOMS = [2, 2.5, 3, 3.78, 4.5, 5.5];

interface State {
  name: string;
  design: ReportPack;
}

/**
 * The report designer (module 01d): a report is a pack of templates, one tab each (A4, A5, receipt…), each with its own
 * paper, an "active" tick and one default (★). A template is bands, Crystal style: Top (once), per list its column
 * headings (on every page), the row (once per entry) and up to two groups, Bottom (once) and the page footer. Things are
 * dragged from the left panel onto a band and placed freely; the right panel shows the options of what is selected.
 * Edit shows the field names; Preview draws the template on sample data exactly as it prints.
 */
@Component({
  selector: 'app-report-designer-page',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCheckboxImports, HlmDropdownMenuImports, HlmFieldImports, HlmInputImports,
    HlmSeparatorImports, HlmSkeletonImports, HlmSpinnerImports, HlmSwitchImports, HlmToggleGroupImports, HlmTooltipImports, FormErrorAlert,
    SelectImports, BandCanvas, ColorField, ElementProps,
  ],
  providers: [
    provideIcons({
      lucideArrowLeft, lucideBarcode, lucideBraces, lucideFileDown, lucideHash, lucideImage, lucideLanguages, lucideMinus, lucidePlus, lucideQrCode,
      lucideRedo2, lucideSearch, lucideSquare, lucideStar, lucideTrash2, lucideType, lucideUndo2, lucideX, lucideZoomIn, lucideZoomOut,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-3' },
  templateUrl: './report-designer.html',
})
export class ReportDesignerPage {
  private readonly api = inject(ReportsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly sanitizer = inject(DomSanitizer);

  protected readonly papers = PAPERS;
  protected readonly themes = THEMES;
  protected readonly palette = PALETTE;
  protected readonly dateParts = DATE_PARTS;
  protected readonly maxTemplates = MAX_TEMPLATES;
  protected readonly paperLabel = paperLabel;
  protected readonly isThermal = isThermal;

  protected readonly meta = signal<ReportMeta | null>(null);
  protected readonly reportId = signal<string | null>(null);
  protected readonly isSystem = signal(false);
  protected readonly usedBy = signal<string[]>([]);
  protected readonly name = signal('');
  protected readonly design = signal<ReportPack | null>(null);
  private readonly savedState = signal<string | null>(null);
  protected readonly tab = signal<string | null>(null);
  protected readonly bandKey = signal<string | null>(null);
  protected readonly elementId = signal<string | null>(null);
  protected readonly mode = signal<'edit' | 'preview'>('edit');
  protected readonly zoom = signal(3);
  protected readonly search = signal('');
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly downloading = signal(false);

  protected readonly sample = signal<SampleSize>('Normal');
  protected readonly preview = signal<SafeHtml | null>(null);
  protected readonly previewError = signal<string | null>(null);
  protected readonly previewBusy = signal(false);
  private readonly frame = viewChild<ElementRef<HTMLIFrameElement>>('frame');

  private readonly history = new DesignerHistory();
  protected readonly canUndo = signal(false);
  protected readonly canRedo = signal(false);

  protected readonly source = computed(() => this.meta()?.sources.find((s) => s.key === this.design()?.source) ?? null);
  protected readonly template = computed(() => this.design()?.templates.find((t) => t.id === this.tab()) ?? null);
  protected readonly width = computed(() => {
    const t = this.template();
    return t ? round(contentWidth(t)) : 190;
  });
  protected readonly baseSize = computed(() => (this.template()?.theme === 'Compact' ? 8 : 9));
  protected readonly prompts = computed(() => this.design()?.prompts ?? []);
  protected readonly dirty = computed(() => {
    const d = this.design();
    return !!d && JSON.stringify({ name: this.name(), design: d }) !== this.savedState();
  });

  /** The bands of the open template, in page order, with what the left strip says about each. */
  protected readonly bands = computed(() => {
    const t = this.template();
    if (!t) return [];
    return bandsOf(t).map(({ key, band }) => ({ key, band, ...this.describeBand(t, key) }));
  });

  protected readonly selectedElement = computed<ReportElement | null>(() => {
    const t = this.template();
    const key = this.bandKey();
    const id = this.elementId();
    if (!t || !key || !id) return null;
    return bandOf(t, key)?.elements.find((e) => e.id === id) ?? null;
  });

  protected readonly selectedSection = computed<ReportSection | null>(() => {
    const t = this.template();
    const key = this.bandKey();
    if (!t || !key || !key.includes('.')) return null;
    return t.sections.find((s) => s.id === key.split('.')[0]) ?? null;
  });

  /** Every field, grouped for the left panel: the document, each list, the company, and the values asked when printing. */
  protected readonly fieldGroups = computed(() => {
    const s = this.source();
    const m = this.meta();
    if (!s || !m) return [];
    const q = this.search().trim().toLowerCase();
    const match = (label: string, key: string) => !q || label.toLowerCase().includes(q) || key.toLowerCase().includes(q);
    const groups = [
      { label: s.label, list: null as string | null, fields: s.fields.map((f) => ({ key: f.key, label: f.label })) },
      ...s.lists.map((l) => ({ label: l.label, list: l.key, fields: l.fields.map((f) => ({ key: `${l.key}.${f.key}`, label: f.label })) })),
      { label: 'Company', list: null, fields: m.company.map((f) => ({ key: f.key, label: f.label })) },
      { label: 'Asked when printing', list: null, fields: this.prompts().map((p) => ({ key: `ask.${p.key}`, label: p.label })) },
    ];
    return groups.map((g) => ({ ...g, fields: g.fields.filter((f) => match(f.label, f.key)) })).filter((g) => g.fields.length);
  });

  constructor() {
    void this.load();
    // the preview: drawn a moment after the last change, while Preview is open
    let timer: ReturnType<typeof setTimeout> | undefined;
    let asked = 0;
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
    effect(() => {
      const design = this.design();
      const templateId = this.tab();
      const sample = this.sample();
      if (this.mode() !== 'preview' || !design || !templateId) return;
      clearTimeout(timer);
      timer = setTimeout(() => untracked(async () => {
        const ask = ++asked;
        this.previewBusy.set(true);
        try {
          const doc = await firstValueFrom(this.api.preview({ design, templateId, sample }));
          if (ask !== asked) return;
          this.preview.set(this.sanitizer.bypassSecurityTrustHtml(doc.html));
          this.previewError.set(null);
        } catch (error) {
          if (ask === asked) this.previewError.set(problemMessage(error));
        } finally {
          if (ask === asked) this.previewBusy.set(false);
        }
      }), 300);
    });
  }

  // ---- loading and saving ----

  private async load(): Promise<void> {
    try {
      const id = this.route.snapshot.paramMap.get('id');
      const meta = await firstValueFrom(this.api.meta());
      this.meta.set(meta);
      if (id && id !== 'new') {
        const r = await firstValueFrom(this.api.report(id));
        this.reportId.set(r.id);
        this.isSystem.set(r.isSystem);
        this.usedBy.set(r.usedBy);
        this.open(r.name, r.design, true);
      } else {
        const source = this.route.snapshot.queryParamMap.get('source') ?? meta.sources[0]?.key;
        await this.startNew(source, false);
      }
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  /** A new report on a source: one A4 template, its ready design or blank. */
  private async startNew(source: string, blank: boolean): Promise<void> {
    const t = await firstValueFrom(this.api.starter(source, 'A4', 'Portrait', blank));
    const label = this.meta()?.sources.find((s) => s.key === source)?.label ?? 'Report';
    this.open(this.name() || `My ${label.toLowerCase()}`, { version: 1, source, templates: [{ ...t, isDefault: true }], prompts: [] }, false);
  }

  private open(name: string, design: ReportPack, saved: boolean): void {
    this.name.set(name);
    this.design.set(design);
    const state = JSON.stringify({ name, design });
    this.savedState.set(saved ? state : null);
    this.history.reset(state);
    this.syncHistory();
    const keep = design.templates.find((t) => t.id === this.tab());
    this.tab.set(keep?.id ?? design.templates.find((t) => t.isDefault)?.id ?? design.templates[0]?.id ?? null);
    this.clearSelection();
  }

  protected async changeSource(value: unknown): Promise<void> {
    if (typeof value !== 'string' || !value || value === this.design()?.source || this.reportId()) return;
    try {
      this.name.set('');
      await this.startNew(value, false);
      toast(`Now a ${this.source()?.label.toLowerCase()} report`, { description: 'Started from its ready design.' });
    } catch (error) {
      toastError(error);
    }
  }

  protected async save(): Promise<void> {
    const design = this.design();
    const name = this.name().trim();
    if (!design || this.saving()) return;
    if (!name) {
      toast.error('Give the report a name');
      return;
    }
    this.saving.set(true);
    try {
      const id = this.reportId();
      const saved = id ? await firstValueFrom(this.api.save(id, name, design)) : await firstValueFrom(this.api.create(name, design));
      this.reportId.set(saved.id);
      this.isSystem.set(saved.isSystem);
      this.usedBy.set(saved.usedBy);
      this.name.set(saved.name);
      this.design.set(saved.design);
      const state = JSON.stringify({ name: saved.name, design: saved.design });
      this.savedState.set(state);
      this.history.rebase(state);
      if (!id) void this.router.navigate(['/app/settings/print/reports', saved.id], { replaceUrl: true });
      toast.success(`Report "${saved.name}" saved`);
    } catch (error) {
      toastError(error);
    } finally {
      this.saving.set(false);
    }
  }

  // ---- history ----

  private commit(design: ReportPack, merge = false): void {
    this.design.set(design);
    if (this.history.record(JSON.stringify({ name: this.name(), design }), merge)) this.syncHistory();
  }

  protected rename(event: Event): void {
    this.name.set((event.target as HTMLInputElement).value);
    const d = this.design();
    if (d && this.history.record(JSON.stringify({ name: this.name(), design: d }), true)) this.syncHistory();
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
    const s = JSON.parse(json) as State;
    this.name.set(s.name);
    this.design.set(s.design);
    if (!s.design.templates.some((t) => t.id === this.tab())) this.tab.set(s.design.templates[0]?.id ?? null);
    if (this.elementId() && !this.selectedElement()) this.elementId.set(null);
    this.syncHistory();
  }

  private syncHistory(): void {
    this.canUndo.set(this.history.canUndo);
    this.canRedo.set(this.history.canRedo);
  }

  // ---- templates (tabs) ----

  private updateTemplate(fn: (t: ReportTemplate) => ReportTemplate, merge = false): void {
    const d = this.design();
    const id = this.tab();
    if (!d || !id) return;
    this.commit({ ...d, templates: d.templates.map((t) => (t.id === id ? fn(t) : t)) }, merge);
  }

  protected setTemplate<K extends keyof ReportTemplate>(key: K, value: ReportTemplate[K], merge = false): void {
    this.updateTemplate((t) => ({ ...t, [key]: value }), merge);
  }

  protected openTab(id: string): void {
    if (id === this.tab()) return;
    this.tab.set(id);
    this.clearSelection();
  }

  /** Ticks a template on or off. The default moves to another active one when it is switched off. */
  protected setActive(id: string, active: boolean): void {
    const d = this.design();
    if (!d) return;
    let templates = d.templates.map((t) => (t.id === id ? { ...t, active } : t));
    const def = templates.find((t) => t.isDefault);
    if (!active && def?.id === id) {
      const next = templates.find((t) => t.active && t.id !== id);
      templates = templates.map((t) => ({ ...t, isDefault: t.id === (next?.id ?? id) }));
    }
    this.commit({ ...d, templates });
    toast(active ? 'Template switched on' : 'Template switched off', { description: active ? 'It can be chosen when printing.' : 'It never prints.' });
  }

  protected makeDefault(id: string): void {
    const d = this.design();
    if (!d) return;
    const t = d.templates.find((x) => x.id === id);
    if (!t || t.isDefault) return;
    this.commit({ ...d, templates: d.templates.map((x) => ({ ...x, isDefault: x.id === id, active: x.id === id ? true : x.active })) });
    toast.success(`"${t.name}" prints by default`);
  }

  /** A new tab: blank or the ready design on a paper, or the open template fitted to another paper. */
  protected async addTemplate(paper: PaperSize, how: 'blank' | 'ready' | 'copy'): Promise<void> {
    const d = this.design();
    const current = this.template();
    if (!d) return;
    if (d.templates.length >= MAX_TEMPLATES) {
      toast.error(`A report has at most ${MAX_TEMPLATES} templates`);
      return;
    }
    try {
      let t: ReportTemplate;
      if (how === 'copy' && current) {
        t = { ...fitTemplate(structuredClone(current), paper, current.orientation), id: newId('t'), isDefault: false, active: true };
        t.name = this.uniqueName(paperLabel(paper));
      } else {
        t = await firstValueFrom(this.api.starter(d.source, paper, 'Portrait', how === 'blank'));
        t = { ...t, isDefault: false, active: true, name: this.uniqueName(t.name) };
      }
      this.commit({ ...d, templates: [...d.templates, t] });
      this.tab.set(t.id);
      this.clearSelection();
      toast.success(`Template "${t.name}" added`, {
        description: how === 'copy' ? `A copy of "${current?.name}", fitted to ${paperLabel(paper)}.` : how === 'blank' ? 'Drag fields onto its bands.' : 'The ready design.',
      });
    } catch (error) {
      toastError(error);
    }
  }

  protected removeTemplate(): void {
    const d = this.design();
    const t = this.template();
    if (!d || !t) return;
    if (d.templates.length === 1) {
      toast.error('A report needs at least one template');
      return;
    }
    let templates = d.templates.filter((x) => x.id !== t.id);
    if (t.isDefault) templates = templates.map((x, i) => ({ ...x, isDefault: i === Math.max(0, templates.findIndex((y) => y.active)) }));
    this.commit({ ...d, templates });
    this.tab.set(templates[0].id);
    this.clearSelection();
    toast(`Template "${t.name}" removed`, { description: 'Undo (Ctrl+Z) brings it back.' });
  }

  private uniqueName(base: string): string {
    const taken = new Set(this.design()?.templates.map((t) => t.name.toLowerCase()) ?? []);
    let name = base;
    for (let i = 2; taken.has(name.toLowerCase()); i++) name = `${base} ${i}`;
    return name.slice(0, 40);
  }

  /** Another paper for the open template: the design is fitted to it. */
  protected setPaper(value: unknown): void {
    const t = this.template();
    if (typeof value !== 'string' || !value || !t || value === t.paper) return;
    this.updateTemplate((x) => fitTemplate(x, value as PaperSize, x.orientation));
    toast(`Fitted to ${paperLabel(value as PaperSize)}`, { description: 'Positions, sizes and fonts were scaled to the new width.' });
  }

  protected setOrientation(value: unknown): void {
    const t = this.template();
    if ((value !== 'Portrait' && value !== 'Landscape') || !t || value === t.orientation) return;
    this.updateTemplate((x) => fitTemplate(x, x.paper, value as PageOrientation));
  }

  protected setMargin(event: Event): void {
    const t = this.template();
    const v = Number((event.target as HTMLInputElement).value);
    if (!t || !Number.isFinite(v)) return;
    const [min, max] = isThermal(t.paper) ? [0, 8] : [3, 25];
    this.setTemplate('margin', Math.min(max, Math.max(min, Math.round(v * 2) / 2)));
  }

  protected setTheme(value: unknown): void {
    if (typeof value === 'string' && value) this.setTemplate('theme', value as ReportTemplate['theme']);
  }

  protected setTemplateName(event: Event): void {
    const v = (event.target as HTMLInputElement).value.trim();
    if (v) this.setTemplate('name', v.slice(0, 40));
  }

  protected templateEmpty(t: ReportTemplate): boolean {
    return isEmptyTemplate(t);
  }

  // ---- bands ----

  private describeBand(t: ReportTemplate, key: string): { label: string; hint: string; kind: 'once' | 'list' | 'row' | 'group' | 'footer' } {
    const listLabel = (id: string) => {
      const s = t.sections.find((x) => x.id === id);
      return this.source()?.lists.find((l) => l.key === s?.list)?.label ?? 'List';
    };
    if (key === 'top') return { label: 'Top', hint: 'Once, at the start', kind: 'once' };
    if (key === 'bottom') return { label: 'Bottom', hint: 'Once, after the lists', kind: 'once' };
    if (key === 'footer') return { label: 'Page footer', hint: 'Every page', kind: 'footer' };
    const [sid, part, end] = key.split('.');
    if (part === 'headings') return { label: `${listLabel(sid)} · headings`, hint: 'On every page', kind: 'list' };
    if (part === 'row') return { label: `${listLabel(sid)} · row`, hint: 'Once per entry', kind: 'row' };
    const g = t.sections.find((s) => s.id === sid)?.groups.find((x) => x.id === part);
    const by = g ? this.groupLabel(g) : 'group';
    return end === 'head' ? { label: `Group head · ${by}`, hint: 'Before each group', kind: 'group' } : { label: `Group total · ${by}`, hint: 'After each group', kind: 'group' };
  }

  protected groupLabel(g: ReportGroup): string {
    const label = fieldLabel(this.meta(), this.design()?.source ?? '', g.field);
    return g.datePart === 'None' ? label : `${label} (${g.datePart.toLowerCase()})`;
  }

  protected selectBand(key: string): void {
    this.bandKey.set(key);
    this.elementId.set(null);
  }

  protected selectElement(key: string, id: string | null): void {
    this.bandKey.set(key);
    this.elementId.set(id);
  }

  protected clearSelection(): void {
    this.bandKey.set(null);
    this.elementId.set(null);
  }

  protected changeBand(key: string, change: BandChange): void {
    this.updateTemplate((t) => withBand(t, key, change.band), change.merge);
  }

  protected setBand<K extends keyof ReportBand>(key: string, prop: K, value: ReportBand[K]): void {
    const t = this.template();
    const band = t ? bandOf(t, key) : null;
    if (band) this.updateTemplate((x) => withBand(x, key, { ...band, [prop]: value }));
  }

  protected setBandHeight(key: string, event: Event): void {
    const t = this.template();
    const band = t ? bandOf(t, key) : null;
    const v = Number((event.target as HTMLInputElement).value);
    if (!band || !Number.isFinite(v)) return;
    const min = Math.max(0, ...band.elements.map((e) => e.y + (e.type === 'Line' && !e.vertical ? 0.5 : e.h)));
    this.setBand(key, 'height', round(Math.min(250, Math.max(min, v))));
  }

  /** Something dropped from the left panel. A list field dropped on its row also gets a column heading. */
  protected drop(key: string, d: BandDrop): void {
    const t = this.template();
    if (!t) return;
    const p = d.payload;
    if ('kind' in p) {
      this.place(key, this.newElement(key, p.kind, d.x, d.y));
      return;
    }
    this.placeField(key, p.field, d.x, d.y);
  }

  /** A click on the left panel: added at the bottom of the selected band (or Top). */
  protected add(p: DragPayload): void {
    const t = this.template();
    if (!t) return;
    const key = this.bandKey() ?? 'top';
    const band = bandOf(t, key) ?? t.top;
    const y = round(band.elements.length ? band.height : 1);
    if ('kind' in p) this.place(key, this.newElement(key, p.kind, 0, y));
    else this.placeField(key, p.field, 0, y);
  }

  protected dragStart(event: DragEvent, p: DragPayload): void {
    event.dataTransfer?.setData(DRAG_TYPE, JSON.stringify(p));
    event.dataTransfer?.setData('text/plain', 'field' in p ? p.field : p.kind);
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'copy';
  }

  private newElement(key: string, kind: PaletteKind, x: number, y: number): ReportElement {
    const t = this.template()!;
    const field = kind === 'Field' ? (this.fieldsFor(key)[0]?.key ?? null) : null;
    const e = fromPalette(kind, x, y, this.width(), field);
    if (kind === 'PageNumber' && key !== 'footer') toast('Page numbers print in the page margin', { description: 'On the side where it is placed.' });
    return t.theme === 'Compact' && e.size == null && (e.type === 'Text' || e.type === 'Field') ? { ...e, h: 4 } : e;
  }

  private placeField(key: string, field: string, x: number, y: number): void {
    const t = this.template();
    const m = this.meta();
    const source = this.design()?.source ?? '';
    if (!t) return;
    const dot = field.indexOf('.');
    const list = this.source()?.lists.find((l) => l.key === field.slice(0, dot));
    const bandList = listOfBand(t, key);
    if (list && bandList !== list.key) {
      toast.error(`"${fieldLabel(m, source, field)}" is a ${list.label.toLowerCase()} field`, {
        description: t.sections.some((s) => s.list === list.key) ? `Drop it on the ${list.label} row, heading or group bands.` : `Add a ${list.label} list first (select a band, then "+ List").`,
      });
      return;
    }
    const type = fieldType(m, source, field);
    const urdu = /nameUr$/i.test(field);
    const w = list ? (urdu ? 40 : type === 'Text' ? 45 : 24) : 50;
    const align = urdu ? 'Right' : alignFor(type);
    const e = makeElement('Field', Math.max(0, Math.min(x, this.width() - Math.min(w, this.width()))), y, Math.min(w, this.width()), urdu ? 7 : 5, {
      field, align, ...(urdu ? { font: 'Urdu' as const, dir: 'Rtl' as const } : {}),
    });
    this.place(key, e);
    // a column needs a heading: added on the list's headings band, above it, when that spot is free
    if (list && isRowBand(key)) {
      const sid = key.split('.')[0];
      const headings = bandOf(this.template()!, `${sid}.headings`);
      const free = headings && !headings.elements.some((h) => h.x < e.x + e.w && e.x < h.x + h.w);
      if (headings && free) {
        const label = fieldLabel(m, source, field);
        const h = makeElement('Text', e.x, 1, e.w, Math.max(4, headings.height - 2), { text: label, bold: true, align: urdu ? 'Right' : align });
        this.updateTemplate((x2) => withBand(x2, `${sid}.headings`, { ...headings, height: Math.max(headings.height, 6), elements: [...headings.elements, h] }), true);
      }
    }
  }

  private place(key: string, e: ReportElement): void {
    const t = this.template();
    const band = t ? bandOf(t, key) : null;
    if (!band) return;
    const bottom = e.y + (e.type === 'Line' && !e.vertical ? 0.5 : e.h);
    this.updateTemplate((x) => withBand(x, key, { ...band, height: Math.max(band.height, round(bottom)), elements: [...band.elements, e] }));
    this.selectElement(key, e.id);
  }

  /** What an element shows on the design: its words with fields as [Label], or [Field label] with its total. */
  protected readonly describe = computed(() => {
    const m = this.meta();
    const source = this.design()?.source ?? '';
    const prompts = this.prompts();
    const name = (key: string) => `[${fieldLabel(m, source, key, prompts)}]`;
    const sums: Record<string, string> = { Sum: 'Σ ', Count: '# ', Avg: 'Avg ', Min: 'Min ', Max: 'Max ', Running: 'Run. ' };
    return (e: ReportElement): string => {
      switch (e.type) {
        case 'Field':
          return `${e.prefix ?? ''}${sums[e.aggregate] ?? ''}${name(e.field ?? '')}${e.suffix ?? ''}`;
        case 'PageNumber':
          return (e.text ?? 'Page {page} of {pages}').replace('{page}', '1').replace('{pages}', '2');
        default:
          return (e.text ?? '').replace(/\{\{\s*([\w.]+)(\|[^}]*)?\s*\}\}/g, (_, k: string) => name(k));
      }
    };
  });

  // ---- the selected element ----

  /** The fields an element in this band can show: the document, its list's fields (in a list band), the company, prompts. */
  protected fieldsFor(key: string): FieldChoice[] {
    const s = this.source();
    const m = this.meta();
    const t = this.template();
    if (!s || !m || !t) return [];
    const list = listOfBand(t, key);
    const l = s.lists.find((x) => x.key === list);
    return [
      ...(l ? l.fields.map((f) => ({ key: `${l.key}.${f.key}`, label: f.label, group: l.label, type: f.type })) : []),
      ...s.fields.map((f) => ({ ...f, group: s.label })),
      ...this.prompts().map((p) => ({ key: `ask.${p.key}`, label: p.label, group: 'Asked when printing', type: 'Text' as const })),
      ...m.company.map((f) => ({ ...f, group: 'Company' })),
    ];
  }

  protected readonly selectedFields = computed(() => {
    const key = this.bandKey();
    return key ? this.fieldsFor(key) : [];
  });

  protected readonly bandChoices = computed(() => this.bands().map((b) => ({ key: b.key, label: b.label })));

  protected patchElement(p: ElementPatch): void {
    const key = this.bandKey();
    const id = this.elementId();
    const t = this.template();
    const band = key && t ? bandOf(t, key) : null;
    if (!band || !id) return;
    const elements = band.elements.map((e) => (e.id === id ? { ...e, ...p.changes } : e));
    const changed = elements.find((e) => e.id === id)!;
    const bottom = changed.y + (changed.type === 'Line' && !changed.vertical ? 0.5 : changed.h);
    this.updateTemplate((x) => withBand(x, key!, { ...band, height: Math.max(band.height, round(bottom)), elements }), p.merge);
  }

  /** Moves the selected element to another band (a list field only to its own list's bands). */
  protected moveElement(to: unknown): void {
    const from = this.bandKey();
    const e = this.selectedElement();
    const t = this.template();
    if (typeof to !== 'string' || !from || !e || !t || to === from) return;
    const target = bandOf(t, to);
    if (!target) return;
    const list = e.field?.includes('.') ? e.field.split('.')[0] : null;
    if (list && this.source()?.lists.some((l) => l.key === list) && listOfBand(t, to) !== list) {
      toast.error('A list field stays in its list', { description: 'Move it to a heading, row or group band of that list.' });
      return;
    }
    const source = bandOf(t, from)!;
    const y = Math.min(e.y, Math.max(0, target.height - e.h));
    const moved = { ...e, y: Math.max(0, round(y)) };
    let next = withBand(t, from, { ...source, elements: source.elements.filter((x) => x.id !== e.id) });
    next = withBand(next, to, { ...target, height: Math.max(target.height, round(moved.y + moved.h)), elements: [...target.elements, moved] });
    this.updateTemplate(() => next);
    this.selectElement(to, e.id);
  }

  protected removeElement(): void {
    const key = this.bandKey();
    const id = this.elementId();
    const t = this.template();
    const band = key && t ? bandOf(t, key) : null;
    if (!band || !id) return;
    this.updateTemplate((x) => withBand(x, key!, { ...band, elements: band.elements.filter((e) => e.id !== id) }));
    this.elementId.set(null);
  }

  protected duplicateElement(): void {
    const key = this.bandKey();
    const e = this.selectedElement();
    const t = this.template();
    const band = key && t ? bandOf(t, key) : null;
    if (!band || !e) return;
    const copy = { ...e, id: newId('e'), x: round(Math.min(e.x + 3, Math.max(0, this.width() - e.w))), y: round(e.y + 3) };
    this.place(key!, copy);
  }

  // ---- lists and groups ----

  private updateSection(id: string, fn: (s: ReportSection) => ReportSection): void {
    this.updateTemplate((t) => ({ ...t, sections: t.sections.map((s) => (s.id === id ? fn(s) : s)) }));
  }

  protected addSection(): void {
    const t = this.template();
    const lists = this.source()?.lists ?? [];
    if (!t || !lists.length) return;
    if (t.sections.length >= MAX_SECTIONS) {
      toast.error(`A template has at most ${MAX_SECTIONS} lists`);
      return;
    }
    const list = lists.find((l) => !t.sections.some((s) => s.list === l.key)) ?? lists[0];
    const thermal = isThermal(t.paper);
    const s: ReportSection = { id: newId('s'), list: list.key, headings: emptyBand(thermal ? 5 : 8), row: emptyBand(thermal ? 5 : 7), groups: [], repeatHeadings: true };
    this.updateTemplate((x) => ({ ...x, sections: [...x.sections, s] }));
    this.selectBand(`${s.id}.row`);
    toast.success(`${list.label} list added`, { description: 'Drag its fields onto the row band.' });
  }

  protected updateSectionRepeat(id: string, on: boolean): void {
    this.updateSection(id, (s) => ({ ...s, repeatHeadings: on }));
  }

  protected removeSection(id: string): void {
    this.updateTemplate((t) => ({ ...t, sections: t.sections.filter((s) => s.id !== id) }));
    this.clearSelection();
    toast('List removed', { description: 'Undo (Ctrl+Z) brings it back.' });
  }

  protected setSectionList(id: string, value: unknown): void {
    if (typeof value !== 'string' || !value) return;
    const s = this.template()?.sections.find((x) => x.id === id);
    if (!s || s.list === value) return;
    const has = [s.headings, s.row, ...s.groups.flatMap((g) => [g.head, g.foot])].some((b) => b.elements.length);
    if (has) {
      toast.error('Empty the list first', { description: "Its bands hold the old list's fields." });
      return;
    }
    this.updateSection(id, (x) => ({ ...x, list: value, groups: [] }));
  }

  protected addGroup(sid: string): void {
    const t = this.template();
    const s = t?.sections.find((x) => x.id === sid);
    const list = this.source()?.lists.find((l) => l.key === s?.list);
    if (!t || !s || !list) return;
    if (s.groups.length >= MAX_GROUPS) {
      toast.error(`A list breaks into at most ${MAX_GROUPS} groups`);
      return;
    }
    const field = list.fields.find((f) => f.type === 'Date') ?? list.fields.find((f) => f.type === 'Text') ?? list.fields[0];
    const key = `${list.key}.${field.key}`;
    const date = field.type === 'Date';
    const thermal = isThermal(t.paper);
    const g: ReportGroup = {
      id: newId('g'), field: key, datePart: date ? 'Month' : 'None',
      head: { ...emptyBand(thermal ? 5 : 7), elements: [makeElement('Field', 0, 1, Math.min(80, this.width()), 5, { field: key, bold: true, format: 'Auto', dateFormat: date ? 'MMMM yyyy' : null })] },
      foot: emptyBand(thermal ? 5 : 7),
    };
    this.updateSection(sid, (x) => ({ ...x, groups: [...x.groups, g] }));
    this.selectBand(`${sid}.${g.id}.head`);
    toast.success(`Grouped by ${this.groupLabel(g)}`, { description: 'Put its totals (Σ) on the group total band.' });
  }

  protected setGroup(sid: string, gid: string, changes: Partial<ReportGroup>): void {
    this.updateSection(sid, (s) => ({ ...s, groups: s.groups.map((g) => (g.id === gid ? { ...g, ...changes } : g)) }));
  }

  protected setDatePart(sid: string, gid: string, value: unknown): void {
    if (value === 'None' || value === 'Day' || value === 'Month' || value === 'Year') this.setGroup(sid, gid, { datePart: value });
  }

  protected setGroupField(sid: string, gid: string, value: unknown): void {
    if (typeof value !== 'string' || !value) return;
    const date = fieldType(this.meta(), this.design()?.source ?? '', value) === 'Date';
    this.setGroup(sid, gid, { field: value, datePart: date ? 'Month' : 'None' });
  }

  protected removeGroup(sid: string, gid: string): void {
    this.updateSection(sid, (s) => ({ ...s, groups: s.groups.filter((g) => g.id !== gid) }));
    this.clearSelection();
  }

  protected listFields(list: string): FieldChoice[] {
    const l = this.source()?.lists.find((x) => x.key === list);
    return l ? l.fields.map((f) => ({ key: `${l.key}.${f.key}`, label: f.label, group: l.label, type: f.type })) : [];
  }

  protected isDateField(key: string): boolean {
    return fieldType(this.meta(), this.design()?.source ?? '', key) === 'Date';
  }

  // ---- prompts ----

  protected addPrompt(): void {
    const d = this.design();
    if (!d) return;
    const prompts = d.prompts ?? [];
    if (prompts.length >= MAX_PROMPTS) {
      toast.error(`At most ${MAX_PROMPTS} questions`);
      return;
    }
    let n = prompts.length + 1;
    while (prompts.some((p) => p.key === `value${n}`)) n++;
    this.commit({ ...d, prompts: [...prompts, { key: `value${n}`, label: `Value ${n}` }] });
  }

  protected setPrompt(index: number, prop: 'key' | 'label', event: Event): void {
    const d = this.design();
    let v = (event.target as HTMLInputElement).value.trim();
    if (!d || !v) return;
    if (prop === 'key') {
      v = v.replace(/[^A-Za-z0-9]/g, '').replace(/^[^a-z]+/i, '');
      v = (v.charAt(0).toLowerCase() + v.slice(1)).slice(0, 24);
      if (!v) return;
    }
    this.commit({ ...d, prompts: (d.prompts ?? []).map((p, i) => (i === index ? { ...p, [prop]: v.slice(0, 60) } : p)) });
  }

  protected removePrompt(index: number): void {
    const d = this.design();
    if (d) this.commit({ ...d, prompts: (d.prompts ?? []).filter((_, i) => i !== index) });
  }

  // ---- view ----

  protected setMode(value: unknown): void {
    if (value === 'edit' || value === 'preview') this.mode.set(value);
  }

  protected setSample(value: unknown): void {
    if (value === 'Normal' || value === 'ManyRows') this.sample.set(value);
  }

  protected zoomStep(dir: number): void {
    const i = ZOOMS.findIndex((z) => z >= this.zoom() - 0.01);
    this.zoom.set(ZOOMS[Math.min(ZOOMS.length - 1, Math.max(0, (i < 0 ? ZOOMS.length - 1 : i) + dir))]);
  }

  protected zoomLabel(): string {
    return `${Math.round((this.zoom() / 3.78) * 100)}%`;
  }

  /** Fits the preview's paper to the frame (the frame runs no script; same origin, so this page reaches in). */
  protected fitFrame(): void {
    const frame = this.frame()?.nativeElement;
    const doc = frame?.contentDocument;
    const paper = doc?.querySelector<HTMLElement>('.paper');
    if (!frame || !doc || !paper) return;
    doc.documentElement.style.zoom = '1';
    doc.documentElement.style.zoom = String(Math.min(1, (frame.clientWidth - 24) / paper.offsetWidth));
  }

  protected async downloadPdf(): Promise<void> {
    const design = this.design();
    const t = this.template();
    if (!design || !t) return;
    this.downloading.set(true);
    try {
      saveBlob(await firstValueFrom(this.api.previewPdf({ design, templateId: t.id, sample: this.sample() })), `${this.name() || 'report'} - ${t.name}.pdf`);
      toast.success('Sample PDF downloaded');
    } catch (error) {
      toastError(error);
    } finally {
      this.downloading.set(false);
    }
  }

  // ---- keyboard ----

  @HostListener('window:keydown', ['$event'])
  protected key(ev: KeyboardEvent): void {
    const target = ev.target as HTMLElement | null;
    const typing = !!target && (/^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName) || target.isContentEditable || target.getAttribute('role') === 'combobox');
    const ctrl = ev.ctrlKey || ev.metaKey;
    if (ctrl && ev.key.toLowerCase() === 's') {
      ev.preventDefault();
      void this.save();
      return;
    }
    if (typing || this.mode() !== 'edit') return;
    if (ctrl && ev.key.toLowerCase() === 'z' && !ev.shiftKey) {
      ev.preventDefault();
      this.undo();
    } else if (ctrl && (ev.key.toLowerCase() === 'y' || (ev.key.toLowerCase() === 'z' && ev.shiftKey))) {
      ev.preventDefault();
      this.redo();
    } else if (!this.selectedElement()) {
      if (ev.key === 'Escape') this.clearSelection();
    } else if (ev.key === 'Delete' || ev.key === 'Backspace') {
      ev.preventDefault();
      this.removeElement();
    } else if (ctrl && ev.key.toLowerCase() === 'd') {
      ev.preventDefault();
      this.duplicateElement();
    } else if (ev.key === 'Escape') {
      this.elementId.set(null);
    } else if (ev.key.startsWith('Arrow')) {
      ev.preventDefault();
      const e = this.selectedElement()!;
      const step = ev.shiftKey ? 5 : 0.5;
      const dx = ev.key === 'ArrowLeft' ? -step : ev.key === 'ArrowRight' ? step : 0;
      const dy = ev.key === 'ArrowUp' ? -step : ev.key === 'ArrowDown' ? step : 0;
      this.patchElement({
        changes: { x: round(Math.min(Math.max(0, e.x + dx), Math.max(0, this.width() - e.w))), y: round(Math.max(0, e.y + dy)) },
        merge: !ev.repeat ? false : true,
      });
    }
  }
}
