import { boxFrom, clampGroupMove, hitsInBox } from './designer-selection';

describe('designer selection', () => {
  const els = [
    { id: 'a', x: 2, y: 2, w: 10, h: 5 },
    { id: 'b', x: 20, y: 2, w: 10, h: 5 },
    { id: 'line', x: 2, y: 15, w: 40, h: 0 },
  ];

  it('draws a box from either corner', () => {
    expect(boxFrom(10, 8, 2, 1)).toEqual({ x: 2, y: 1, w: 8, h: 7 });
  });

  it('selects what the box touches', () => {
    expect(hitsInBox(els, boxFrom(0, 0, 15, 10))).toEqual(['a']);
    expect(hitsInBox(els, boxFrom(0, 0, 25, 10))).toEqual(['a', 'b']);
    expect(hitsInBox(els, boxFrom(30, 14, 35, 16))).toEqual(['line']);
    expect(hitsInBox(els, boxFrom(45, 20, 48, 22))).toEqual([]);
  });

  it('stops a group at the edge of the label', () => {
    const group = [els[0], els[1]];
    expect(clampGroupMove(group, -5, 0, 50, 25)).toEqual([-2, 0]);
    expect(clampGroupMove(group, 30, 30, 50, 25)).toEqual([20, 18]);
    expect(clampGroupMove(group, 1, 1, 50, 25)).toEqual([1, 1]);
  });
});
