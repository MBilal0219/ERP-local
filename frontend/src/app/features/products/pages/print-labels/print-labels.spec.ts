import { LabelData, LabelTemplate, PrinterProfile } from '../../data-access/labels.api';
import { expand, pickPrinter, quickData, summary } from './print-labels';

const d = (title: string) => ({ title, code: title, symbology: 'Code128', fields: {} }) as LabelData;

const printer = (id: string, change: Partial<PrinterProfile> = {}): PrinterProfile => ({
  id, name: id, branchId: null, branchName: null, kind: 'LabelRoll', dpi: 203, offsetXMm: 0, offsetYMm: 0, isDefault: false, isActive: true,
  remarks: null, ...change,
});

describe('print labels', () => {
  it('expands lines into one label per copy, skipping empty ones', () => {
    const labels = expand([{ data: d('A'), copies: 2 }, { data: null, copies: 5 }, { data: d('B'), copies: 0 }, { data: d('C'), copies: 1 }]);
    expect(labels.map((l) => l.title)).toEqual(['A', 'A', 'C']);
  });

  it('summarises lines for the print log', () => {
    expect(summary([{ data: d('Tap'), copies: 12 }, { data: d('Valve · Dozen'), copies: 1 }])).toBe('Tap × 12, Valve · Dozen × 1');
    const many = Array.from({ length: 8 }, (_, i) => ({ data: d(`I${i}`), copies: 1 }));
    expect(summary(many, 6)).toBe('I0 × 1, I1 × 1, I2 × 1, I3 × 1, I4 × 1, I5 × 1 and 2 more');
  });

  it('prints a quick code as itself', () => {
    expect(quickData('ABC-1')).toEqual(expect.objectContaining({ title: 'ABC-1', code: 'ABC-1', symbology: 'Code128' }));
  });

  it('picks the template printer, then the branch default, then the all-branches default', () => {
    const printers = [
      printer('any-default', { isDefault: true }),
      printer('lahore-default', { isDefault: true, branchId: 'lhr' }),
      printer('zebra'),
      printer('off', { isActive: false }),
    ];
    const template = { printerProfileId: 'zebra' } as LabelTemplate;
    expect(pickPrinter(printers, template, 'lhr')?.id).toBe('zebra');
    expect(pickPrinter(printers, null, 'lhr')?.id).toBe('lahore-default');
    expect(pickPrinter(printers, null, 'khi')?.id).toBe('any-default');
    expect(pickPrinter(printers, { printerProfileId: 'off' } as LabelTemplate, null)?.id).toBe('any-default');
    expect(pickPrinter([], null, null)).toBeNull();
  });
});
