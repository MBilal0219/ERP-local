import { LabelData, LabelElement } from '../../data-access/labels.api';

/** Placeholders a QR link or fields text can use, and the label field each one takes. */
export const CONTENT_TOKENS: { token: string; field: string }[] = [
  { token: '{CODE}', field: 'code' },
  { token: '{SKU}', field: 'sku' },
  { token: '{NAME}', field: 'name' },
  { token: '{VARIANT}', field: 'variant' },
  { token: '{BATCH}', field: 'batch' },
  { token: '{DATE}', field: 'date' },
  { token: '{PRICE}', field: 'price' },
  { token: '{UNIT}', field: 'unit' },
  { token: '{QTY}', field: 'qty' },
  { token: '{STORE}', field: 'store' },
  { token: '{COMPANY}', field: 'company' },
  { token: '{PHONE}', field: 'branchPhone' },
];

/** Shown in the designer when the company has no products yet. */
export const DEMO_DATA: LabelData = {
  title: 'Sample item',
  code: 'SKU-001',
  symbology: 'Code128',
  fields: {
    name: 'Sample item', nameUr: 'نمونہ', sku: 'SKU-001', code: 'SKU-001', unit: 'Pcs', pack: '1 Pcs', qty: '1', price: '1,250', wholesale: '1,100',
    dealer: '1,000', batch: 'B-0001', date: '18/12/2026', store: 'Main store', company: 'Your company', branchPhone: '0300 0000000', variant: null,
  },
};

/** Fills {CODE}, {SKU}… from the label's values; a token without a value becomes empty. */
export function fillTokens(template: string, data: LabelData): string {
  let out = template;
  for (const t of CONTENT_TOKENS) out = out.split(t.token).join(t.field === 'code' ? (data.code ?? data.fields['sku'] ?? '') : (data.fields[t.field] ?? ''));
  return out;
}

/** What a code element encodes: the item's code, or for QR / Data Matrix a link, text from fields or a contact card. */
export function codeValue(el: LabelElement, data: LabelData): string {
  const code = data.code ?? data.fields['sku'] ?? '';
  switch (el.content) {
    case 'Link':
    case 'Fields':
      return fillTokens(el.template ?? '', data).trim() || code;
    case 'VCard': {
      const lines = ['BEGIN:VCARD', 'VERSION:3.0', `ORG:${data.fields['company'] ?? ''}`, `FN:${data.fields['company'] ?? ''}`];
      if (data.fields['branchPhone']) lines.push(`TEL:${data.fields['branchPhone']}`);
      lines.push('END:VCARD');
      return lines.join('\n');
    }
    default:
      return code;
  }
}

/** A field element's text; in the designer an empty field shows its name in brackets so it can be placed. */
export function fieldText(el: LabelElement, data: LabelData, placeholders: boolean, label: string): string {
  const value = el.kind === 'Text' ? (el.text ?? '') : (data.fields[el.field ?? ''] ?? '');
  return value || (placeholders && el.kind === 'Field' ? `‹${label}›` : '');
}

const mono = new Map<string, Promise<string>>();

/**
 * The logo as a thermal printer prints it: black where the picture is dark (or opaque on a transparent background),
 * white elsewhere. Cached per logo.
 */
export function monochrome(dataUrl: string, threshold = 160): Promise<string> {
  let done = mono.get(dataUrl);
  if (!done) {
    done = new Promise<string>((resolve) => {
      const img = new Image();
      img.onload = () => {
        const canvas = document.createElement('canvas');
        canvas.width = img.naturalWidth || 1;
        canvas.height = img.naturalHeight || 1;
        const ctx = canvas.getContext('2d');
        if (!ctx) return resolve(dataUrl);
        ctx.drawImage(img, 0, 0);
        const pixels = ctx.getImageData(0, 0, canvas.width, canvas.height);
        const d = pixels.data;
        for (let i = 0; i < d.length; i += 4) {
          const alpha = d[i + 3] / 255;
          const light = (0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2]) * alpha + 255 * (1 - alpha);
          const v = light < threshold ? 0 : 255;
          d[i] = d[i + 1] = d[i + 2] = v;
          d[i + 3] = 255;
        }
        ctx.putImageData(pixels, 0, 0);
        resolve(canvas.toDataURL('image/png'));
      };
      img.onerror = () => resolve(dataUrl);
      img.src = dataUrl;
    });
    mono.set(dataUrl, done);
  }
  return done;
}
