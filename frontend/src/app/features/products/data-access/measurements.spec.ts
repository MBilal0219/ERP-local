import { MeasureLevel, planFromTemplate } from './measurements.api';

const level = (caption: string, unitId: string | null, qty: number | null, isRateUnit = false): MeasureLevel =>
  ({ caption, unitId, unitCode: null, qty, isRateUnit, allowTransaction: true });

describe('planFromTemplate', () => {
  it('single: only the base unit', () => {
    expect(planFromTemplate({ mode: 'Single', levels: [level('Pcs', 'pcs', null)] })).toEqual({ baseUnitId: 'pcs', rows: [], baseIsRate: true });
  });

  it('dual: the count is a packing each line sizes', () => {
    const plan = planFromTemplate({ mode: 'Dual', levels: [level('THAN', null, 300), level('Gaz', 'gaz', null, true)] });
    expect(plan.baseUnitId).toBe('gaz');
    expect(plan.rows).toEqual([{ kind: 'Pack', unitId: '', packName: 'THAN', defQty: 300, defRef: 'U:gaz', allowLineOverride: true, isActive: true, isRateUnit: false }]);
    expect(plan.baseIsRate).toBe(true);
  });

  it('structured: nearest level first; packings chain, unit levels convert to the base', () => {
    const plan = planFromTemplate({ mode: 'Structured', levels: [level('Carton', null, 12, true), level('Dozen', 'dzn', 10), level('Pcs', 'pcs', null)] });
    expect(plan.rows.map((r) => [r.kind, r.unitId || r.packName, r.defQty, r.defRef])).toEqual([
      ['Standard', 'dzn', 10, 'U:pcs'],
      ['Pack', 'Carton', 12, 'U:dzn'],
    ]);
    expect(plan.baseIsRate).toBe(false);
  });
});
