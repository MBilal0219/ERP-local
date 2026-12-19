/**
 * The document designer's template (module 01d): the page, then every element on its own, placed in mm inside the page
 * margins (from the top-left of the printable area). The list order is the layer order (last = on top). The server keeps
 * the same shape (CanvasTemplate) and draws it: template + sample data = the page.
 */

export type PageFormat = 'A4' | 'A5' | 'Thermal80' | 'Thermal58' | 'Custom';
export type PageOrientation = 'Portrait' | 'Landscape';
export type CanvasDocType = 'SaleInvoice' | 'Voucher' | 'Letterhead';
export type ElementType = 'Text' | 'Rect' | 'Ellipse' | 'Line' | 'Image' | 'Barcode' | 'Qr' | 'Table' | 'PageNumber' | 'Signature';
export type TextAlign = 'Left' | 'Center' | 'Right' | 'Justify';
export type VerticalAlign = 'Top' | 'Middle' | 'Bottom';
export type TextDirection = 'Auto' | 'Ltr' | 'Rtl';
export type CanvasFont = 'Sans' | 'Serif' | 'Mono' | 'Narrow' | 'Urdu' | 'Arabic';
export type StrokeStyle = 'Solid' | 'Dashed' | 'Dotted';
export type ImageFit = 'Contain' | 'Cover' | 'Fill';
export type BarcodeFormat = 'Code128' | 'Ean13';
export type QrLevel = 'L' | 'M' | 'Q' | 'H';
export type TableBorders = 'Grid' | 'Rows' | 'Outer' | 'None';
export type ValueFormat = 'Text' | 'Number' | 'Money' | 'Qty';
export type SampleVariant = 'Normal' | 'LongText' | 'ManyRows' | 'BigAmounts' | 'Empty';
export type RenderMode = 'Edit' | 'Print';

export interface CanvasPage {
  format: PageFormat;
  orientation: PageOrientation;
  width: number;
  height: number;
  marginTop: number;
  marginRight: number;
  marginBottom: number;
  marginLeft: number;
}

/** Font sizes in pt; lengths in mm; border width in pt; opacity in %. */
export interface ElementStyle {
  font: CanvasFont;
  fontSize: number;
  bold: boolean;
  italic: boolean;
  underline: boolean;
  color: string;
  background: string | null;
  align: TextAlign;
  vAlign: VerticalAlign;
  dir: TextDirection;
  lineHeight: number;
  letterSpacing: number;
  padding: number;
  borderWidth: number;
  borderColor: string;
  borderStyle: StrokeStyle;
  radius: number;
  fill: string | null;
  opacity: number;
}

export interface CodeSettings {
  format: BarcodeFormat;
  showText: boolean;
  level: QrLevel;
  foreground: string;
  background: string;
}

export interface ImageSettings {
  /** `logo` = the company logo; else an uploaded picture (data URL). */
  src: string | null;
  fit: ImageFit;
}

export interface TableColumn {
  id: string;
  header: string;
  headerUr: string | null;
  /** What each row shows, e.g. `{{qty|qty}} {{unit}}`. */
  value: string;
  /** mm; the columns share the table's width in proportion. */
  width: number;
  align: TextAlign;
  format: ValueFormat;
  dir: TextDirection;
}

export interface TableSettings {
  source: string;
  columns: TableColumn[];
  headerBackground: string;
  headerColor: string;
  headerSize: number;
  headerBold: boolean;
  showHeaderUr: boolean;
  bodySize: number;
  bodyColor: string;
  stripeColor: string | null;
  borders: TableBorders;
  borderColor: string;
  borderWidth: number;
  padding: number;
}

export interface CanvasElement {
  id: string;
  type: ElementType;
  name: string | null;
  x: number;
  y: number;
  w: number;
  h: number;
  rotation: number;
  locked: boolean;
  hidden: boolean;
  group: string | null;
  text: string | null;
  style: ElementStyle;
  image?: ImageSettings | null;
  code?: CodeSettings | null;
  table?: TableSettings | null;
}

export interface CanvasTemplate {
  version: number;
  doc: CanvasDocType;
  starter: string;
  page: CanvasPage;
  elements: CanvasElement[];
}

export interface CanvasStarter {
  key: string;
  doc: CanvasDocType | null;
  label: string;
  description: string;
}

export interface CanvasField {
  key: string;
  label: string;
  list: string | null;
}

/** What the designer offers: the ready designs, and per kind of document its placeholders and lists. */
export interface CanvasMeta {
  starters: CanvasStarter[];
  fields: Record<CanvasDocType, CanvasField[]>;
  lists: Record<CanvasDocType, string[]>;
}

export const PX_PER_MM = 96 / 25.4;
export const MAX_ELEMENTS = 300;
export const MAX_IMAGE_CHARS = 900_000;

export const FORMATS: { value: PageFormat; label: string; hint: string }[] = [
  { value: 'A4', label: 'A4', hint: '210 × 297 mm' },
  { value: 'A5', label: 'A5', hint: '148 × 210 mm' },
  { value: 'Thermal80', label: '80 mm roll', hint: 'Receipt printers' },
  { value: 'Thermal58', label: '58 mm roll', hint: 'Small receipt printers' },
  { value: 'Custom', label: 'Custom', hint: 'Your own size' },
];

export const DOC_LABELS: Record<CanvasDocType, string> = { SaleInvoice: 'Sales invoice', Voucher: 'Voucher', Letterhead: 'Letterhead' };

export const VARIANTS: { value: SampleVariant; label: string }[] = [
  { value: 'Normal', label: 'Normal' },
  { value: 'LongText', label: 'Long names and text' },
  { value: 'ManyRows', label: 'Many rows' },
  { value: 'BigAmounts', label: 'Big amounts' },
  { value: 'Empty', label: 'Optional fields empty' },
];

export const FONTS: { value: CanvasFont; label: string }[] = [
  { value: 'Sans', label: 'Sans' },
  { value: 'Serif', label: 'Serif' },
  { value: 'Mono', label: 'Mono' },
  { value: 'Narrow', label: 'Narrow' },
  { value: 'Urdu', label: 'Urdu (Nastaliq)' },
  { value: 'Arabic', label: 'Arabic (Naskh)' },
];

export const TYPE_LABELS: Record<ElementType, string> = {
  Text: 'Text', Rect: 'Box', Ellipse: 'Circle', Line: 'Line', Image: 'Image', Barcode: 'Barcode', Qr: 'QR code', Table: 'Table',
  PageNumber: 'Page number', Signature: 'Signature',
};

export const TYPE_ICONS: Record<ElementType, string> = {
  Text: 'lucideType', Rect: 'lucideSquare', Ellipse: 'lucideCircle', Line: 'lucideMinus', Image: 'lucideImage', Barcode: 'lucideBarcode',
  Qr: 'lucideQrCode', Table: 'lucideTable', PageNumber: 'lucideHash', Signature: 'lucidePenLine',
};

export const DEFAULT_STYLE: ElementStyle = {
  font: 'Sans', fontSize: 10, bold: false, italic: false, underline: false, color: '#1F2A2A', background: null, align: 'Left', vAlign: 'Top',
  dir: 'Auto', lineHeight: 1.3, letterSpacing: 0, padding: 0, borderWidth: 0, borderColor: '#1F2A2A', borderStyle: 'Solid', radius: 0, fill: null,
  opacity: 100,
};

export const DEFAULT_CODE: CodeSettings = { format: 'Code128', showText: true, level: 'M', foreground: '#000000', background: '#FFFFFF' };

export const DEFAULT_TABLE_STYLE: Omit<TableSettings, 'source' | 'columns'> = {
  headerBackground: '#0F4C4C', headerColor: '#FFFFFF', headerSize: 8.5, headerBold: true, showHeaderUr: false, bodySize: 9, bodyColor: '#1F2A2A',
  stripeColor: null, borders: 'Rows', borderColor: '#D9D6CE', borderWidth: 0.75, padding: 1.2,
};

const DEFAULT_COLUMN: Omit<TableColumn, 'id' | 'header' | 'value' | 'width'> = { headerUr: null, align: 'Left', format: 'Text', dir: 'Auto' };

/** The server leaves out empty values; the designer works on complete elements. */
export function normalize(t: CanvasTemplate): CanvasTemplate {
  return {
    ...t,
    elements: (t.elements ?? []).map((e) => ({
      ...e,
      name: e.name ?? null,
      rotation: e.rotation ?? 0,
      locked: !!e.locked,
      hidden: !!e.hidden,
      group: e.group ?? null,
      text: e.text ?? null,
      style: { ...DEFAULT_STYLE, ...(e.style ?? {}) },
      image: e.image ? { ...e.image, fit: e.image.fit ?? 'Contain', src: e.image.src ?? null } : null,
      code: e.code ? { ...DEFAULT_CODE, ...e.code } : null,
      table: e.table
        ? { ...DEFAULT_TABLE_STYLE, ...e.table, stripeColor: e.table.stripeColor ?? null, columns: e.table.columns.map((c) => ({ ...DEFAULT_COLUMN, ...c, headerUr: c.headerUr ?? null })) }
        : null,
    })),
  };
}

/** A page of a format, as the server makes it: real sizes, usual margins; landscape turns a sheet (a roll stays upright). */
export function pageOf(format: PageFormat, orientation: PageOrientation, width = 210, height = 297): CanvasPage {
  const [w, h, m] =
    format === 'A5' ? [148, 210, 8] : format === 'Thermal80' ? [80, 200, 2] : format === 'Thermal58' ? [58, 160, 2] : format === 'Custom' ? [width, height, 10] : [210, 297, 10];
  const roll = isThermal(format);
  const turn = orientation === 'Landscape' && !roll && format !== 'Custom';
  return {
    format, orientation: roll ? 'Portrait' : orientation, width: turn ? h : w, height: turn ? w : h, marginTop: m, marginRight: m, marginBottom: m, marginLeft: m,
  };
}

export function contentWidth(p: CanvasPage): number {
  return p.width - p.marginLeft - p.marginRight;
}

export function contentHeight(p: CanvasPage): number {
  return p.height - p.marginTop - p.marginBottom;
}

export function isThermal(f: PageFormat): boolean {
  return f === 'Thermal80' || f === 'Thermal58';
}

/** A short id not used in the template yet. */
export function newId(prefix: string, taken: Iterable<string>): string {
  const used = new Set(taken);
  const base = prefix.toLowerCase().replace(/[^a-z0-9]/g, '').slice(0, 12) || 'el';
  for (let i = 1; ; i++) {
    const id = `${base}${i}`;
    if (!used.has(id)) return id;
  }
}

// ---- The elements library ----

export type LibraryCategory = 'Basic' | 'Language' | 'Business' | 'Advanced';

export interface LibraryItem {
  key: string;
  label: string;
  icon: string;
  category: LibraryCategory;
  /** Only for these documents (a table needs a list). */
  docs?: CanvasDocType[];
  make: (doc: CanvasDocType) => Omit<CanvasElement, 'id' | 'x' | 'y'>;
}

function el(type: ElementType, w: number, h: number, text: string | null, style: Partial<ElementStyle> = {}, extra: Partial<CanvasElement> = {}): Omit<CanvasElement, 'id' | 'x' | 'y'> {
  return { type, name: null, w, h, rotation: 0, locked: false, hidden: false, group: null, text, style: { ...DEFAULT_STYLE, ...style }, image: null, code: null, table: null, ...extra };
}

const URDU: Partial<ElementStyle> = { font: 'Urdu', dir: 'Rtl', align: 'Right', fontSize: 14, lineHeight: 1.9 };

/** A table with the usual columns for the document's list. */
export function defaultTable(doc: CanvasDocType): TableSettings {
  const col = (id: string, header: string, headerUr: string | null, value: string, width: number, extra: Partial<TableColumn> = {}): TableColumn =>
    ({ ...DEFAULT_COLUMN, id, header, headerUr, value, width, ...extra });
  if (doc === 'Voucher')
    return {
      ...DEFAULT_TABLE_STYLE, source: 'lines', columns: [
        col('no', '#', null, '{{no}}', 8, { align: 'Center' }), col('code', 'Code', 'کوڈ', '{{code}}', 20), col('account', 'Account', 'کھاتہ', '{{account}}', 52),
        col('narration', 'Narration', 'تفصیل', '{{narration}}', 50), col('debit', 'Debit', 'ڈیبٹ', '{{debit}}', 30, { align: 'Right', format: 'Money' }),
        col('credit', 'Credit', 'کریڈٹ', '{{credit}}', 30, { align: 'Right', format: 'Money' }),
      ],
    };
  return {
    ...DEFAULT_TABLE_STYLE, source: 'items', columns: [
      col('no', '#', null, '{{no}}', 8, { align: 'Center' }), col('name', 'Item', 'آئٹم', '{{name}}', 70), col('qty', 'Qty', 'تعداد', '{{qty|qty}} {{unit}}', 26, { align: 'Right' }),
      col('rate', 'Rate', 'ریٹ', '{{rate}}', 26, { align: 'Right', format: 'Money' }), col('discount', 'Discount', 'رعایت', '{{discount}}', 24, { align: 'Right', format: 'Money' }),
      col('amount', 'Amount', 'رقم', '{{amount}}', 36, { align: 'Right', format: 'Money' }),
    ],
  };
}

export const LIBRARY: LibraryItem[] = [
  { key: 'text', label: 'Text', icon: 'lucideType', category: 'Basic', make: () => el('Text', 60, 7, 'Text') },
  { key: 'heading', label: 'Heading', icon: 'lucideHeading', category: 'Basic', make: () => el('Text', 100, 10, 'Heading', { fontSize: 18, bold: true, color: '#0F4C4C' }) },
  { key: 'paragraph', label: 'Paragraph', icon: 'lucidePilcrow', category: 'Basic', make: () => el('Text', 110, 22, 'Write the paragraph here. It wraps inside its box and keeps its line spacing.', { fontSize: 9.5, lineHeight: 1.45 }) },
  { key: 'label', label: 'Label', icon: 'lucideTag', category: 'Basic', make: () => el('Text', 30, 5, 'LABEL', { fontSize: 7.5, bold: true, color: '#5B6461', letterSpacing: 0.6 }) },
  { key: 'box', label: 'Box', icon: 'lucideSquare', category: 'Basic', make: () => el('Rect', 50, 25, null, { borderWidth: 0.75, borderColor: '#D9D6CE', radius: 1.5 }) },
  { key: 'circle', label: 'Circle', icon: 'lucideCircle', category: 'Basic', make: () => el('Ellipse', 20, 20, null, { borderWidth: 0.75, borderColor: '#0F4C4C' }) },
  { key: 'line', label: 'Line', icon: 'lucideMinus', category: 'Basic', make: () => el('Line', 80, 2, null, { borderWidth: 1, borderColor: '#1F2A2A' }) },
  { key: 'divider', label: 'Divider', icon: 'lucideSeparatorHorizontal', category: 'Basic', make: () => el('Line', 190, 2, null, { borderWidth: 0.75, borderColor: '#D9D6CE', borderStyle: 'Dashed' }) },
  { key: 'logo', label: 'Image / logo', icon: 'lucideImage', category: 'Basic', make: () => el('Image', 28, 20, null, {}, { image: { src: 'logo', fit: 'Contain' }, name: 'Logo' }) },
  { key: 'container', label: 'Empty container', icon: 'lucideSquareDashed', category: 'Basic', make: () => el('Rect', 80, 40, null, { borderWidth: 0.5, borderColor: '#9AA19E', borderStyle: 'Dashed', radius: 1 }) },

  { key: 'en', label: 'English text', icon: 'lucideCaseSensitive', category: 'Language', make: () => el('Text', 60, 7, 'English text', { dir: 'Ltr' }) },
  { key: 'ur', label: 'Urdu text', icon: 'lucideLanguages', category: 'Language', make: () => el('Text', 60, 12, 'اردو متن', URDU) },
  { key: 'ar', label: 'Arabic text', icon: 'lucideLanguages', category: 'Language', make: () => el('Text', 60, 10, 'نص عربي', { font: 'Arabic', dir: 'Rtl', align: 'Right', fontSize: 13 }) },
  { key: 'multi', label: 'Multiline', icon: 'lucideAlignLeft', category: 'Language', make: () => el('Text', 80, 16, 'First line\nSecond line\nThird line', { lineHeight: 1.4 }) },
  { key: 'field', label: 'Placeholder', icon: 'lucideBraces', category: 'Language', make: () => el('Text', 50, 7, '{{doc.number}}') },

  { key: 'company', label: 'Company name', icon: 'lucideBuilding2', category: 'Business', make: () => el('Text', 110, 10, '{{company.name}}', { fontSize: 18, bold: true, color: '#0F4C4C' }, { name: 'Company name' }) },
  { key: 'companyUr', label: 'Company (Urdu)', icon: 'lucideLanguages', category: 'Business', make: () => el('Text', 70, 13, '{{company.nameUr}}', { ...URDU, fontSize: 16, color: '#0F4C4C' }, { name: 'Company name (Urdu)' }) },
  { key: 'clogo', label: 'Company logo', icon: 'lucideImage', category: 'Business', make: () => el('Image', 24, 18, null, {}, { image: { src: 'logo', fit: 'Contain' }, name: 'Logo' }) },
  { key: 'branch', label: 'Branch', icon: 'lucideGitBranch', category: 'Business', make: () => el('Text', 70, 6, '{{branch.name}} · {{branch.address}}', { fontSize: 8.5, color: '#5B6461' }) },
  { key: 'docno', label: 'Document no', icon: 'lucideHash', category: 'Business', make: () => el('Text', 45, 7, 'No. {{doc.number}}', { bold: true }) },
  { key: 'docdate', label: 'Document date', icon: 'lucideCalendar', category: 'Business', make: () => el('Text', 45, 6, 'Date: {{doc.date}}') },
  { key: 'customer', label: 'Customer name', icon: 'lucideUser', category: 'Business', make: (d) => el('Text', 90, 7, d === 'Voucher' ? '{{doc.party}}' : '{{customer.name}}', { bold: true, fontSize: 11 }) },
  { key: 'address', label: 'Customer address', icon: 'lucideMapPin', category: 'Business', docs: ['SaleInvoice'], make: () => el('Text', 90, 10, '{{customer.address}}', { fontSize: 9 }) },
  { key: 'contact', label: 'Contact', icon: 'lucidePhone', category: 'Business', make: () => el('Text', 120, 6, '{{company.phone}} · {{company.email}} · {{company.website}}', { fontSize: 8.5, color: '#5B6461' }) },
  { key: 'signature', label: 'Signature', icon: 'lucidePenLine', category: 'Business', make: () => el('Signature', 45, 14, 'Authorised signature', { align: 'Center', fontSize: 8.5, borderWidth: 0.75 }) },
  { key: 'footer', label: 'Footer', icon: 'lucidePanelBottom', category: 'Business', make: () => el('Text', 190, 6, '{{doc.footer}}', { align: 'Center', fontSize: 8, color: '#5B6461' }) },

  { key: 'barcode', label: 'Barcode', icon: 'lucideBarcode', category: 'Advanced', make: () => el('Barcode', 50, 15, '{{doc.number}}', {}, { code: { ...DEFAULT_CODE } }) },
  { key: 'qr', label: 'QR code', icon: 'lucideQrCode', category: 'Advanced', make: () => el('Qr', 22, 22, '{{company.name}} {{doc.number}} {{doc.date}}', {}, { code: { ...DEFAULT_CODE } }) },
  { key: 'table', label: 'Table', icon: 'lucideTable', category: 'Advanced', docs: ['SaleInvoice', 'Voucher'], make: (d) => el('Table', 190, 60, null, {}, { table: defaultTable(d) }) },
  { key: 'page', label: 'Page number', icon: 'lucideFileDigit', category: 'Advanced', make: () => el('PageNumber', 40, 5, 'Page {page} of {pages}', { align: 'Right', fontSize: 8, color: '#5B6461' }) },
  { key: 'image', label: 'Static image', icon: 'lucideImagePlus', category: 'Advanced', make: () => el('Image', 40, 30, null, {}, { image: { src: null, fit: 'Contain' } }) },
];

export const CATEGORIES: LibraryCategory[] = ['Basic', 'Language', 'Business', 'Advanced'];
