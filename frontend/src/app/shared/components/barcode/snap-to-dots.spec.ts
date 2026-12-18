import { snapToDots } from './barcode';

describe('snapToDots', () => {
  it('shrinks the bars to a whole number of printer dots per module', () => {
    // 67 modules (3 units each) in 40 mm at 203 dpi: 4.77 dots a module → 4 dots → 268 dots = 33.533 mm.
    const mm = snapToDots(67 * 3, 40, 203, true)!;
    expect(mm).toBeCloseTo(33.533, 3);
    const dotsPerModule = (mm / 25.4) * 203 / 67;
    expect(Math.abs(dotsPerModule - Math.round(dotsPerModule))).toBeLessThan(0.01);
  });

  it('never grows the code past its box', () => {
    for (const dpi of [203, 300, 600]) {
      for (const width of [20, 33.3, 50, 80]) {
        const mm = snapToDots(95 * 3, width, dpi, true);
        if (mm !== null) expect(mm).toBeLessThanOrEqual(width);
      }
    }
  });

  it('leaves QR codes, missing sizes and too-narrow boxes alone', () => {
    expect(snapToDots(201, 40, 203, false)).toBeNull();
    expect(snapToDots(201, null, 203, true)).toBeNull();
    expect(snapToDots(201, 40, null, true)).toBeNull();
    expect(snapToDots(0, 40, 203, true)).toBeNull();
    // 200 modules in 10 mm at 203 dpi is under one dot a module.
    expect(snapToDots(600, 10, 203, true)).toBeNull();
  });
});
