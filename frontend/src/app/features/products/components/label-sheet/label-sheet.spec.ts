import { LabelData, LabelDesign } from '../../data-access/labels.api';
import { layoutPages, pageCount } from './label-sheet';

const data = (n: number): LabelData[] =>
  Array.from({ length: n }, (_, i) => ({ title: `Item ${i}`, code: `C${i}`, symbology: 'Code128', fields: {} }) as LabelData);

const a4: LabelDesign = {
  sheet: { layout: 'Sheet', pageWidthMm: 210, pageHeightMm: 297, columns: 3, rows: 8, gapXMm: 2, gapYMm: 1, marginTopMm: 10, marginLeftMm: 5 },
  elements: [],
  thermal: false,
} as LabelDesign;

const roll: LabelDesign = { ...a4, sheet: { ...a4.sheet, layout: 'Roll' } } as LabelDesign;

describe('layoutPages', () => {
  it('fills an A4 sheet row by row with gaps and margins', () => {
    const pages = layoutPages({ widthMm: 64, heightMm: 33, design: a4, labels: data(26) });
    expect(pages.length).toBe(2);
    expect(pages[0].cells.length).toBe(24);
    expect(pages[1].cells.length).toBe(2);
    expect(pages[0]).toEqual(expect.objectContaining({ widthMm: 210, heightMm: 297 }));
    expect(pages[0].cells[0]).toEqual(expect.objectContaining({ x: 5, y: 10 }));
    expect(pages[0].cells[1]).toEqual(expect.objectContaining({ x: 5 + 66, y: 10 }));
    expect(pages[0].cells[3]).toEqual(expect.objectContaining({ x: 5, y: 10 + 34 }));
  });

  it('gives a roll one label-sized page per label', () => {
    const pages = layoutPages({ widthMm: 50, heightMm: 25, design: roll, labels: data(3) });
    expect(pages.length).toBe(3);
    expect(pages.every((p) => p.widthMm === 50 && p.heightMm === 25 && p.cells.length === 1)).toBe(true);
    expect(pages[2].cells[0].data.title).toBe('Item 2');
  });

  it('stops at maxPages for the preview', () => {
    expect(layoutPages({ widthMm: 64, heightMm: 33, design: a4, labels: data(100) }, 1).length).toBe(1);
    expect(layoutPages({ widthMm: 50, heightMm: 25, design: roll, labels: data(100) }, 1).length).toBe(1);
  });

  it('counts pages the same way', () => {
    expect(pageCount(a4, 25)).toBe(2);
    expect(pageCount(a4, 24)).toBe(1);
    expect(pageCount(roll, 7)).toBe(7);
  });
});
