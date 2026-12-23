import { PaperSize } from '../../../core/print/print.service';

/**
 * Band reports (module 01d): the client's copy of the server's report model (Printing/Reports/ReportModel.cs). A report is a
 * pack of templates (A4, A5, receipt…); each template is bands (top, lists with headings / row / groups, bottom, page footer)
 * and every band holds elements placed in mm from its top-left.
 */
export type PageOrientation = 'Portrait' | 'Landscape';
export type ReportTheme = 'Classic' | 'Modern' | 'Minimal' | 'Compact';
export type ElementKind = 'Text' | 'Field' | 'Line' | 'Box' | 'Image' | 'Qr' | 'Barcode' | 'PageNumber';
export type Aggregate = 'None' | 'Sum' | 'Count' | 'Avg' | 'Min' | 'Max' | 'Running';
export type FieldFormat = 'Auto' | 'Text' | 'Number' | 'Money' | 'Qty' | 'Date' | 'Words' | 'Upper';
export type DatePart = 'None' | 'Day' | 'Month' | 'Year';
export type ReportFont = 'Theme' | 'Sans' | 'Serif' | 'Mono' | 'Narrow' | 'Urdu';
export type TextAlign = 'Left' | 'Center' | 'Right' | 'Justify';
export type VerticalAlign = 'Top' | 'Middle' | 'Bottom';
export type TextDirection = 'Auto' | 'Ltr' | 'Rtl';
export type StrokeStyle = 'Solid' | 'Dashed' | 'Dotted';
export type ImageFit = 'Contain' | 'Cover' | 'Fill';
export type BarcodeFormat = 'Code128' | 'Ean13';
export type WatermarkKind = 'None' | 'Text' | 'Logo';
export type FieldType = 'Text' | 'Number' | 'Money' | 'Qty' | 'Date';

export interface ReportElement {
  id: string;
  type: ElementKind;
  x: number;
  y: number;
  w: number;
  h: number;
  text?: string | null;
  field?: string | null;
  aggregate: Aggregate;
  format: FieldFormat;
  dateFormat?: string | null;
  decimals?: number | null;
  blankZero: boolean;
  prefix?: string | null;
  suffix?: string | null;
  showIf?: string | null;
  font: ReportFont;
  size?: number | null;
  bold: boolean;
  italic: boolean;
  underline: boolean;
  color?: string | null;
  align: TextAlign;
  vAlign: VerticalAlign;
  dir: TextDirection;
  fill?: string | null;
  border: number;
  borderColor?: string | null;
  borderStyle: StrokeStyle;
  radius: number;
  padding: number;
  canGrow: boolean;
  vertical: boolean;
  image?: string | null;
  fit: ImageFit;
  barcode: BarcodeFormat;
  showText: boolean;
}

export interface ReportBand {
  height: number;
  elements: ReportElement[];
  shrink: boolean;
  fill?: string | null;
}

export interface ReportGroup {
  id: string;
  field: string;
  datePart: DatePart;
  head: ReportBand;
  foot: ReportBand;
}

export interface ReportSection {
  id: string;
  list: string;
  headings: ReportBand;
  row: ReportBand;
  groups: ReportGroup[];
  repeatHeadings: boolean;
}

export interface ReportTemplate {
  id: string;
  name: string;
  active: boolean;
  isDefault: boolean;
  paper: PaperSize;
  orientation: PageOrientation;
  margin: number;
  theme: ReportTheme;
  accent: string;
  letterhead: boolean;
  top: ReportBand;
  sections: ReportSection[];
  bottom: ReportBand;
  footer: ReportBand;
}

export interface ReportPrompt {
  key: string;
  label: string;
}

export interface ReportPack {
  version: number;
  source: string;
  templates: ReportTemplate[];
  prompts?: ReportPrompt[] | null;
}

export interface Watermark {
  kind: WatermarkKind;
  text?: string | null;
  opacity: number;
  size: number;
  angle: number;
}

export interface LetterheadDesign {
  version: number;
  header: ReportBand;
  footer: ReportBand;
  watermark: Watermark;
}

export interface ReportField {
  key: string;
  label: string;
  type: FieldType;
}

export interface ReportList {
  key: string;
  label: string;
  fields: ReportField[];
}

export interface ReportSource {
  key: string;
  label: string;
  module: string;
  moduleLabel: string;
  fields: ReportField[];
  lists: ReportList[];
}

export interface ReportMeta {
  sources: ReportSource[];
  company: ReportField[];
  dateFormats: string[];
  defaultDateFormat: string;
}

/** The letterhead is designed at this width (A4's content) and scaled down on A5 / B5. */
export const LETTERHEAD_WIDTH = 190;

export const PAPERS: { value: PaperSize; label: string; hint: string }[] = [
  { value: 'A4', label: 'A4', hint: 'Office printers' },
  { value: 'A5', label: 'A5', hint: 'Half an A4 sheet' },
  { value: 'B5', label: 'B5', hint: 'Between A4 and A5 (176 × 250 mm)' },
  { value: 'Thermal80', label: '80 mm roll', hint: 'Counter receipt printers' },
  { value: 'Thermal58', label: '58 mm roll', hint: 'Small receipt printers' },
];

export const THEMES: { value: ReportTheme; label: string; hint: string }[] = [
  { value: 'Modern', label: 'Modern', hint: 'Coloured headings, striped rows' },
  { value: 'Classic', label: 'Classic', hint: 'Ruled boxes, grey headings' },
  { value: 'Minimal', label: 'Minimal', hint: 'Thin lines, small caps headings' },
  { value: 'Compact', label: 'Compact', hint: 'Small text, dashed rules (receipts)' },
];

export const FONTS: { value: ReportFont; label: string }[] = [
  { value: 'Theme', label: 'Theme font' },
  { value: 'Sans', label: 'Sans' },
  { value: 'Serif', label: 'Serif' },
  { value: 'Mono', label: 'Mono' },
  { value: 'Narrow', label: 'Narrow' },
  { value: 'Urdu', label: 'Urdu (Nastaliq)' },
];

export const FORMATS: { value: FieldFormat; label: string }[] = [
  { value: 'Auto', label: 'By its type' },
  { value: 'Text', label: 'Text as is' },
  { value: 'Number', label: 'Number' },
  { value: 'Money', label: 'Money (2 decimals)' },
  { value: 'Qty', label: 'Quantity' },
  { value: 'Date', label: 'Date' },
  { value: 'Words', label: 'Amount in words' },
  { value: 'Upper', label: 'UPPER CASE' },
];

export const AGGREGATES: { value: Aggregate; label: string }[] = [
  { value: 'None', label: 'The value' },
  { value: 'Sum', label: 'Sum' },
  { value: 'Count', label: 'Count' },
  { value: 'Avg', label: 'Average' },
  { value: 'Min', label: 'Smallest' },
  { value: 'Max', label: 'Largest' },
  { value: 'Running', label: 'Running total' },
];

export const DATE_PARTS: { value: DatePart; label: string }[] = [
  { value: 'None', label: 'The value' },
  { value: 'Day', label: 'Day' },
  { value: 'Month', label: 'Month' },
  { value: 'Year', label: 'Year' },
];

/** The things the left panel offers, in its order. */
export const PALETTE: { kind: PaletteKind; label: string; icon: string }[] = [
  { kind: 'Text', label: 'Text', icon: 'lucideType' },
  { kind: 'Urdu', label: 'Urdu text', icon: 'lucideLanguages' },
  { kind: 'Field', label: 'Field', icon: 'lucideBraces' },
  { kind: 'Line', label: 'Line', icon: 'lucideMinus' },
  { kind: 'Box', label: 'Box', icon: 'lucideSquare' },
  { kind: 'Image', label: 'Image', icon: 'lucideImage' },
  { kind: 'Qr', label: 'QR code', icon: 'lucideQrCode' },
  { kind: 'Barcode', label: 'Barcode', icon: 'lucideBarcode' },
  { kind: 'PageNumber', label: 'Page number', icon: 'lucideHash' },
];

export type PaletteKind = ElementKind | 'Urdu';

/** What is dragged from the left panel: a new element, or a field (`doc.total`, `items.qty`). */
export type DragPayload = { kind: PaletteKind } | { field: string };

export const DRAG_TYPE = 'application/x-eas-report';

export const isThermal = (paper: PaperSize): boolean => paper === 'Thermal80' || paper === 'Thermal58';

export function sheet(paper: PaperSize, orientation: PageOrientation): { w: number; h: number } {
  const [w, h] = paper === 'A5' ? [148, 210] : paper === 'B5' ? [176, 250] : paper === 'Thermal80' ? [80, 297] : paper === 'Thermal58' ? [58, 297] : [210, 297];
  return orientation === 'Landscape' && !isThermal(paper) ? { w: h, h: w } : { w, h };
}

export const contentWidth = (t: Pick<ReportTemplate, 'paper' | 'orientation' | 'margin'>): number => sheet(t.paper, t.orientation).w - 2 * t.margin;

export function defaultMargin(paper: PaperSize): number {
  return paper === 'A5' ? 8 : paper === 'B5' ? 9 : paper === 'Thermal80' ? 3 : paper === 'Thermal58' ? 2 : 10;
}

export function paperLabel(paper: PaperSize): string {
  return paper === 'A5' ? 'A5' : paper === 'B5' ? 'B5' : paper === 'Thermal80' ? '80 mm receipt' : paper === 'Thermal58' ? '58 mm receipt' : 'A4';
}

export const round = (v: number, places = 2): number => Math.round(v * 10 ** places) / 10 ** places;

export function newId(prefix: string): string {
  return prefix + Math.random().toString(36).slice(2, 10);
}

export const emptyBand = (height = 0): ReportBand => ({ height, elements: [], shrink: false, fill: null });

/** An element with every option at its default (the theme's look). */
export function element(type: ElementKind, x: number, y: number, w: number, h: number, extra: Partial<ReportElement> = {}): ReportElement {
  return {
    id: newId('e'), type, x: round(x), y: round(y), w: round(w), h: round(h), text: null, field: null, aggregate: 'None', format: 'Auto',
    dateFormat: null, decimals: null, blankZero: false, prefix: null, suffix: null, showIf: null, font: 'Theme', size: null, bold: false,
    italic: false, underline: false, color: null, align: 'Left', vAlign: 'Top', dir: 'Auto', fill: null, border: 0, borderColor: null,
    borderStyle: 'Solid', radius: 0, padding: 0, canGrow: true, vertical: false, image: null, fit: 'Contain', barcode: 'Code128', showText: true,
    ...extra,
  };
}

/** A new element of a palette kind, placed at (x, y) in a band `width` mm wide. */
export function fromPalette(kind: PaletteKind, x: number, y: number, width: number, field: string | null): ReportElement {
  const fit = (w: number) => Math.min(w, width);
  const at = (w: number) => Math.max(0, Math.min(x, width - fit(w)));
  switch (kind) {
    case 'Urdu':
      return element('Text', at(50), y, fit(50), 8, { text: 'اردو متن', font: 'Urdu', dir: 'Rtl', align: 'Right', size: 11 });
    case 'Field':
      return element('Field', at(40), y, fit(40), 5, { field });
    case 'Line':
      return element('Line', at(60), y, fit(60), 0.3, { border: 0.3 });
    case 'Box':
      return element('Box', at(40), y, fit(40), 15, { border: 0.3, radius: 1 });
    case 'Image':
      return element('Image', at(25), y, fit(25), 15, { image: 'logo' });
    case 'Qr':
      return element('Qr', at(20), y, fit(20), 20, { text: '{{doc.number}}' });
    case 'Barcode':
      return element('Barcode', at(50), y, fit(50), 12, { text: '{{doc.number}}' });
    case 'PageNumber':
      return element('PageNumber', at(30), y, fit(30), 4, { text: 'Page {page} of {pages}', align: 'Right' });
    default:
      return element('Text', at(40), y, fit(40), 5, { text: 'Text' });
  }
}

/** Every band of a template with a key the designer uses to address it: top, s1.headings, s1.row, s1.g1.head, bottom, footer. */
export function bandsOf(t: ReportTemplate): { key: string; band: ReportBand }[] {
  const out: { key: string; band: ReportBand }[] = [{ key: 'top', band: t.top }];
  for (const s of t.sections) {
    out.push({ key: `${s.id}.headings`, band: s.headings });
    for (const g of s.groups) out.push({ key: `${s.id}.${g.id}.head`, band: g.head });
    out.push({ key: `${s.id}.row`, band: s.row });
    for (const g of [...s.groups].reverse()) out.push({ key: `${s.id}.${g.id}.foot`, band: g.foot });
  }
  out.push({ key: 'bottom', band: t.bottom }, { key: 'footer', band: t.footer });
  return out;
}

export function bandOf(t: ReportTemplate, key: string): ReportBand | null {
  return bandsOf(t).find((b) => b.key === key)?.band ?? null;
}

/** The template with one band replaced. */
export function withBand(t: ReportTemplate, key: string, band: ReportBand): ReportTemplate {
  if (key === 'top') return { ...t, top: band };
  if (key === 'bottom') return { ...t, bottom: band };
  if (key === 'footer') return { ...t, footer: band };
  const [sid, part, end] = key.split('.');
  return {
    ...t,
    sections: t.sections.map((s) => {
      if (s.id !== sid) return s;
      if (part === 'headings') return { ...s, headings: band };
      if (part === 'row') return { ...s, row: band };
      return { ...s, groups: s.groups.map((g) => (g.id === part ? (end === 'head' ? { ...g, head: band } : { ...g, foot: band }) : g)) };
    }),
  };
}

/** The list a band belongs to (its rows' fields can be placed there), or null for top / bottom / footer. */
export function listOfBand(t: ReportTemplate, key: string): string | null {
  const sid = key.split('.')[0];
  return t.sections.find((s) => s.id === sid)?.list ?? null;
}

export function isRowBand(key: string): boolean {
  return key.endsWith('.row');
}

/** Nothing placed on it: never printed. */
export function isEmptyTemplate(t: ReportTemplate): boolean {
  return bandsOf(t).every((b) => b.band.elements.length === 0);
}

/**
 * The same design on another paper: positions, sizes, band heights and fonts scaled to the new width (fonts never below what
 * prints readably). Receipts get the compact theme and no letterhead (the server's ReportStarters.Fit).
 */
export function fitTemplate(t: ReportTemplate, paper: PaperSize, orientation: PageOrientation): ReportTemplate {
  const thermal = isThermal(paper);
  const o: PageOrientation = thermal ? 'Portrait' : orientation;
  const margin = defaultMargin(paper);
  const k = (sheet(paper, o).w - 2 * margin) / contentWidth(t);
  const scale = (e: ReportElement): ReportElement => ({
    ...e, x: round(e.x * k), y: round(e.y * k), w: round(e.w * k), h: round(e.h * k), padding: round(e.padding * k), radius: round(e.radius * k),
    size: e.size == null ? null : Math.max(e.font === 'Urdu' ? 7 : 6, round(e.size * k)),
  });
  const band = (b: ReportBand): ReportBand => ({ ...b, height: round(b.height * k), elements: b.elements.map(scale) });
  return {
    ...t, paper, orientation: o, margin, letterhead: t.letterhead && !thermal,
    theme: thermal ? 'Compact' : t.theme === 'Compact' ? 'Modern' : t.theme,
    top: band(t.top), bottom: band(t.bottom), footer: band(t.footer),
    sections: t.sections.map((s) => ({
      ...s, headings: band(s.headings), row: band(s.row), groups: s.groups.map((g) => ({ ...g, head: band(g.head), foot: band(g.foot) })),
    })),
  };
}

/** A field's label: `items.qty` → "Items · Quantity", `ask.gate` → the prompt's label, company fields by name. */
export function fieldLabel(meta: ReportMeta | null, source: string, key: string | null | undefined, prompts: ReportPrompt[] = []): string {
  if (!key) return 'No field';
  if (key.startsWith('ask.')) return prompts.find((p) => `ask.${p.key}` === key)?.label ?? key;
  const s = meta?.sources.find((x) => x.key === source);
  const own = s?.fields.find((f) => f.key === key) ?? meta?.company.find((f) => f.key === key);
  if (own) return own.label;
  const [list, name] = key.split('.');
  const l = s?.lists.find((x) => x.key === list);
  const f = l?.fields.find((x) => x.key === name);
  return f ? f.label : key;
}

export function fieldType(meta: ReportMeta | null, source: string, key: string | null | undefined): FieldType | null {
  if (!key) return null;
  const s = meta?.sources.find((x) => x.key === source);
  const own = s?.fields.find((f) => f.key === key) ?? meta?.company.find((f) => f.key === key);
  if (own) return own.type;
  const [list, name] = key.split('.');
  return s?.lists.find((x) => x.key === list)?.fields.find((x) => x.key === name)?.type ?? null;
}

/** What a field type aligns to in a column: numbers right, everything else left. */
export const alignFor = (type: FieldType | null): TextAlign => (type === 'Money' || type === 'Qty' || type === 'Number' ? 'Right' : 'Left');

/** A preview of a date format on 20 Dec 2026 10:30, the way the server prints it (.NET custom format). */
export function sampleDate(format: string): string {
  const d = new Date(2026, 11, 20, 10, 30);
  const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
  const days = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
  const pad = (n: number, w = 2) => String(n).padStart(w, '0');
  const tokens: Record<string, () => string> = {
    dddd: () => days[d.getDay()], ddd: () => days[d.getDay()].slice(0, 3), dd: () => pad(d.getDate()), d: () => String(d.getDate()),
    MMMM: () => months[d.getMonth()], MMM: () => months[d.getMonth()].slice(0, 3), MM: () => pad(d.getMonth() + 1), M: () => String(d.getMonth() + 1),
    yyyy: () => String(d.getFullYear()), yy: () => pad(d.getFullYear() % 100), HH: () => pad(d.getHours()), hh: () => pad(d.getHours() % 12 || 12),
    mm: () => pad(d.getMinutes()), tt: () => (d.getHours() < 12 ? 'AM' : 'PM'),
  };
  return format.replace(/dddd|ddd|dd|d|MMMM|MMM|MM|M|yyyy|yy|HH|hh|mm|tt/g, (t) => tokens[t]());
}

/** The placeholder a text uses for a field. Written in code, not a template: `{{` would start an Angular binding. */
export const placeholder = (key: string): string => '{{' + key + '}}';
