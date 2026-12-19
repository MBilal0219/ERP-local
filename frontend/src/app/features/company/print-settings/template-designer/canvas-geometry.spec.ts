import { CanvasElement, CanvasPage, DEFAULT_STYLE, defaultTable, newId, normalize } from './canvas.model';
import { align, angleTo, clampMove, distribute, fitToPage, resize, resizeColumns, rotatedBounds, snapEdge, snapMove } from './canvas-geometry';

const A4: CanvasPage = { format: 'A4', orientation: 'Portrait', width: 210, height: 297, marginTop: 10, marginRight: 10, marginBottom: 10, marginLeft: 10 };
const A5: CanvasPage = { format: 'A5', orientation: 'Portrait', width: 148, height: 210, marginTop: 8, marginRight: 8, marginBottom: 8, marginLeft: 8 };
const ROLL: CanvasPage = { format: 'Thermal80', orientation: 'Portrait', width: 80, height: 200, marginTop: 2, marginRight: 2, marginBottom: 2, marginLeft: 2 };

const box = (id: string, x: number, y: number, w: number, h: number) => ({ id, x, y, w, h });

describe('canvas geometry', () => {
  it('snaps a moved box to the page centre and draws the guide', () => {
    const r = snapMove({ x: 73, y: 50, w: 40, h: 10 }, [], 190, 277, 2);
    expect(r.dx).toBe(2); // centre 93 → 95
    expect(r.guides).toContainEqual({ axis: 'x', at: 95, from: 0, to: 277 });
  });

  it('snaps to another element\'s edge and leaves alone what is too far', () => {
    const other = { x: 100, y: 100, w: 30, h: 10 };
    const r = snapMove({ x: 20, y: 98.8, w: 40, h: 10 }, [other], 190, 277, 1.5);
    expect(r.dy).toBe(1.2);
    expect(r.guides.some((g) => g.axis === 'y' && g.at === 100)).toBe(true);
    expect(snapMove({ x: 20, y: 150, w: 13, h: 10 }, [other], 190, 277, 1.5)).toMatchObject({ dx: 0, dy: 0 });
  });

  it('finds the equal gap between two neighbours', () => {
    const left = { x: 0, y: 0, w: 20, h: 10 };
    const right = { x: 80, y: 0, w: 20, h: 10 };
    const r = snapMove({ x: 39, y: 0, w: 20, h: 10 }, [left, right], 190, 277, 2);
    expect(r.dx).toBe(1); // 20 .. 40 | 60 .. 80
    expect(r.spacings).toHaveLength(2);
  });

  it('resizes from a corner with the opposite corner fixed, also when turned', () => {
    expect(resize({ x: 10, y: 10, w: 20, h: 10 }, 0, { sx: 1, sy: 1 }, 5, 5)).toEqual({ x: 10, y: 10, w: 25, h: 15 });
    expect(resize({ x: 10, y: 10, w: 20, h: 10 }, 0, { sx: -1, sy: 0 }, 5, 9)).toEqual({ x: 15, y: 10, w: 15, h: 10 });
    expect(resize({ x: 10, y: 10, w: 20, h: 10 }, 0, { sx: 1, sy: 1 }, 20, 0, true)).toEqual({ x: 10, y: 10, w: 40, h: 20 });
    // turned 90°: dragging the right handle down (on the page) widens it, its left side stays where it was
    const turned = resize({ x: 0, y: 0, w: 20, h: 10 }, 90, { sx: 1, sy: 0 }, 0, 10);
    expect(turned.w).toBe(30);
    expect(turned.h).toBe(10);
    expect(rotatedBounds({ ...turned, rotation: 90 }).y).toBeCloseTo(rotatedBounds({ x: 0, y: 0, w: 20, h: 10, rotation: 90 }).y);
    expect(resize({ x: 0, y: 0, w: 5, h: 5 }, 0, { sx: 1, sy: 1 }, -20, -20).w).toBe(1);
  });

  it('turns towards the pointer, sticking to right angles and stepping with Shift', () => {
    expect(angleTo(0, 0, 0, -10, false)).toBe(0);
    expect(angleTo(0, 0, 10, 0.2, false)).toBe(90);
    expect(angleTo(0, 0, 10, 4, true)).toBe(105);
  });

  it('aligns several boxes on each other and one on the page', () => {
    const items = [box('a', 10, 0, 20, 5), box('b', 40, 10, 10, 5)];
    expect(align(items, 'left', 190, 277).get('b')).toEqual({ x: 10, y: 10 });
    expect(align(items, 'right', 190, 277).get('a')).toEqual({ x: 30, y: 0 });
    expect(align([box('c', 0, 0, 90, 10)], 'center', 190, 277).get('c')).toEqual({ x: 50, y: 0 });
  });

  it('distributes three or more boxes with equal gaps', () => {
    const d = distribute([box('a', 0, 0, 10, 5), box('b', 15, 0, 10, 5), box('c', 90, 0, 10, 5)], 'x');
    expect(d.get('b')).toEqual({ x: 45, y: 0 });
    expect(distribute([box('a', 0, 0, 10, 5), box('b', 15, 0, 10, 5)], 'x').size).toBe(0);
  });

  it('keeps a moved group on the page; a roll has no bottom', () => {
    expect(clampMove([{ x: 5, y: 5, w: 10, h: 10 }], -20, 500, 190, 277)).toEqual([-5, 262]);
    expect(clampMove([{ x: 5, y: 5, w: 10, h: 10 }], 0, 500, 76, null)).toEqual([0, 500]);
  });

  it('fits a design to a smaller page without leaving it', () => {
    const els: CanvasElement[] = [
      { id: 't', type: 'Text', name: null, x: 100, y: 200, w: 90, h: 10, rotation: 0, locked: false, hidden: false, group: null, text: 'x', style: { ...DEFAULT_STYLE, fontSize: 16 } },
      { id: 'tb', type: 'Table', name: null, x: 0, y: 50, w: 190, h: 60, rotation: 0, locked: false, hidden: false, group: null, text: null, style: DEFAULT_STYLE, table: defaultTable('SaleInvoice') },
    ];
    const out = fitToPage(els, A4, A5);
    expect(out[0].x + out[0].w).toBeLessThanOrEqual(132 + 0.01);
    expect(out[0].y + out[0].h).toBeLessThanOrEqual(194 + 0.01);
    expect(out[0].style.fontSize).toBeLessThan(16);
    expect(out[1].table!.columns.reduce((s, c) => s + c.width, 0)).toBeLessThan(190);
    const roll = fitToPage(els, A4, ROLL);
    expect(roll[1].w).toBeCloseTo(76);
  });

  it('moves a column boundary, keeping the table as wide', () => {
    const w = resizeColumns([50, 50], 100, 0, 10);
    expect(w).toEqual([60, 40]);
    expect(resizeColumns([50, 50], 100, 0, 100)).toEqual([96, 4]);
    expect(resizeColumns([50, 50], 100, 1, 10)).toEqual([50, 50]);
  });

  it('snaps a resized edge', () => {
    expect(snapEdge(94.2, 'x', [], 190, 277, 1)).toMatchObject({ value: 95 });
    expect(snapEdge(50, 'x', [], 190, 277, 1).guide).toBeNull();
  });

  it('fills in what the server leaves out and makes fresh ids', () => {
    const t = normalize({ version: 1, doc: 'SaleInvoice', starter: 'Blank', page: A4, elements: [{ id: 'a', type: 'Text', x: 0, y: 0, w: 1, h: 1 } as CanvasElement] });
    expect(t.elements[0].style.fontSize).toBe(10);
    expect(t.elements[0].locked).toBe(false);
    expect(newId('Text', ['text1', 'text2'])).toBe('text3');
  });
});
