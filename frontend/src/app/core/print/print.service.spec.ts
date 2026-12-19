import { rollRule } from './print.service';

describe('rollRule', () => {
  it('makes a roll page as long as its content, plus a little to tear off', () => {
    expect(rollRule(80, 120.2)).toBe('@page { size: 80mm 125mm; margin: 0; }');
    expect(rollRule(58, 90)).toBe('@page { size: 58mm 94mm; margin: 0; }');
  });
});
