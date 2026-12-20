import {
  bandOf, bandsOf, contentWidth, element, emptyBand, fieldLabel, fitTemplate, isEmptyTemplate, ReportMeta, ReportTemplate, sampleDate, withBand,
} from './reports.model';

function template(): ReportTemplate {
  return {
    id: 't1', name: 'A4', active: true, isDefault: true, paper: 'A4', orientation: 'Portrait', margin: 10, theme: 'Modern', accent: '#0F4C4C',
    letterhead: true,
    top: { ...emptyBand(20), elements: [element('Text', 0, 2, 190, 8, { text: 'Sales invoice', size: 16 })] },
    sections: [{
      id: 's1', list: 'items', headings: emptyBand(8), repeatHeadings: true,
      row: { ...emptyBand(7), elements: [element('Field', 100, 1, 38, 5, { field: 'items.amount', size: 9, font: 'Urdu' })] },
      groups: [{ id: 'g1', field: 'items.unit', datePart: 'None', head: emptyBand(6), foot: emptyBand(6) }],
    }],
    bottom: emptyBand(20), footer: emptyBand(),
  };
}

describe('report bands', () => {
  it('lists the bands in page order, group heads before the row and totals after', () => {
    expect(bandsOf(template()).map((b) => b.key)).toEqual(['top', 's1.headings', 's1.g1.head', 's1.row', 's1.g1.foot', 'bottom', 'footer']);
  });

  it('replaces one band and leaves the rest', () => {
    const t = withBand(template(), 's1.g1.foot', emptyBand(12));
    expect(bandOf(t, 's1.g1.foot')?.height).toBe(12);
    expect(bandOf(t, 's1.g1.head')?.height).toBe(6);
    expect(bandOf(t, 'top')?.elements.length).toBe(1);
  });

  it('knows an empty template never prints', () => {
    const t = template();
    expect(isEmptyTemplate(t)).toBe(false);
    expect(isEmptyTemplate({ ...t, top: emptyBand(), sections: [] })).toBe(true);
  });
});

describe('fitTemplate', () => {
  it('scales the design to the new width, keeps fonts readable and gives receipts the compact look', () => {
    const t = fitTemplate(template(), 'Thermal80', 'Portrait');
    expect(t.margin).toBe(3);
    expect(contentWidth(t)).toBe(74);
    const k = 74 / 190;
    const amount = t.sections[0].row.elements[0];
    expect(amount.x).toBeCloseTo(100 * k, 1);
    expect(amount.size).toBe(7);   // Urdu never below 7 pt
    expect(t.top.elements[0].size).toBeCloseTo(16 * k, 1);
    expect(t.theme).toBe('Compact');
    expect(t.letterhead).toBe(false);
  });

  it('turns a landscape A5 wider', () => {
    const t = fitTemplate(template(), 'A5', 'Landscape');
    expect(contentWidth(t)).toBe(210 - 16);
    expect(t.theme).toBe('Modern');
  });
});

describe('sampleDate', () => {
  it('previews the date formats the way the server prints them', () => {
    expect(sampleDate('dd-MMM-yyyy')).toBe('20-Dec-2026');
    expect(sampleDate('dd/MM/yy')).toBe('20/12/26');
    expect(sampleDate('dddd, dd MMMM yyyy')).toBe('Sunday, 20 December 2026');
    expect(sampleDate('dd/MM/yyyy hh:mm tt')).toBe('20/12/2026 10:30 AM');
  });
});

describe('fieldLabel', () => {
  const meta: ReportMeta = {
    sources: [{ key: 'sale-invoice', label: 'Sale invoice', module: 'sales', moduleLabel: 'Sales', fields: [{ key: 'doc.total', label: 'Grand total', type: 'Money' }],
      lists: [{ key: 'items', label: 'Items', fields: [{ key: 'qty', label: 'Quantity', type: 'Qty' }] }] }],
    company: [{ key: 'company.name', label: 'Company name', type: 'Text' }], dateFormats: [], defaultDateFormat: 'dd-MMM-yyyy',
  };

  it('names document, list, company and asked fields', () => {
    expect(fieldLabel(meta, 'sale-invoice', 'doc.total')).toBe('Grand total');
    expect(fieldLabel(meta, 'sale-invoice', 'items.qty')).toBe('Quantity');
    expect(fieldLabel(meta, 'sale-invoice', 'company.name')).toBe('Company name');
    expect(fieldLabel(meta, 'sale-invoice', 'ask.gate', [{ key: 'gate', label: 'Gate pass no.' }])).toBe('Gate pass no.');
  });
});
