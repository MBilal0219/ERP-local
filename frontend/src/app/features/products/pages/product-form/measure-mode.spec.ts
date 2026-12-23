import { modeOf } from './product-form';

describe('modeOf', () => {
  it('reads the measurement mode from the units', () => {
    expect(modeOf([])).toBe('single');
    expect(modeOf([{ kind: 'Pack', allowLineOverride: false }])).toBe('structured');
    expect(modeOf([{ kind: 'Standard', allowLineOverride: false }])).toBe('structured');
    expect(modeOf([{ kind: 'Pack', allowLineOverride: false }, { kind: 'Pack', allowLineOverride: true }])).toBe('dual');
  });
});
