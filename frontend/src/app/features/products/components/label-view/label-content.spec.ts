import { LabelElement } from '../../data-access/labels.api';
import { codeValue, DEMO_DATA, fieldText, fillTokens } from './label-content';

const el = (change: Partial<LabelElement>): LabelElement => ({ id: 'a', kind: 'Code', x: 0, y: 0, w: 20, h: 20, ...change });

describe('label content (module 06b step 2)', () => {
  it('fills link and text tokens from the label values', () => {
    expect(fillTokens('https://shop.pk/i/{SKU}', DEMO_DATA)).toBe('https://shop.pk/i/SKU-001');
    expect(fillTokens('{SKU} | {BATCH} | {PRICE}', DEMO_DATA)).toBe('SKU-001 | B-0001 | 1,250');
    expect(fillTokens('{VARIANT}x', DEMO_DATA)).toBe('x');
  });

  it("encodes the item's code, a link, fields or a contact card", () => {
    expect(codeValue(el({ symbology: 'Code128' }), DEMO_DATA)).toBe('SKU-001');
    expect(codeValue(el({ symbology: 'QrCode', content: 'Link', template: 'https://shop.pk/{CODE}' }), DEMO_DATA)).toBe('https://shop.pk/SKU-001');
    expect(codeValue(el({ symbology: 'QrCode', content: 'Fields', template: '  ' }), DEMO_DATA)).toBe('SKU-001');
    const card = codeValue(el({ symbology: 'QrCode', content: 'VCard' }), DEMO_DATA);
    expect(card.startsWith('BEGIN:VCARD')).toBe(true);
    expect(card).toContain('TEL:0300 0000000');
  });

  it('shows an empty field by name only in the designer', () => {
    const data = { ...DEMO_DATA, fields: { ...DEMO_DATA.fields, batch: null } };
    const batch = el({ kind: 'Field', field: 'batch' });
    expect(fieldText(batch, data, true, 'Batch no')).toBe('‹Batch no›');
    expect(fieldText(batch, data, false, 'Batch no')).toBe('');
    expect(fieldText(el({ kind: 'Text', text: 'Batch' }), data, true, '')).toBe('Batch');
  });
});
