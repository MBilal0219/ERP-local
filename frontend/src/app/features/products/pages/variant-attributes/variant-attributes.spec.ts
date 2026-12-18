import { codeOf } from './variant-attributes';

describe('codeOf', () => {
  it('makes the same code the server does: letters and digits, upper case, at most 10', () => {
    expect(codeOf('Red')).toBe('RED');
    expect(codeOf('1/2"')).toBe('12');
    expect(codeOf('Light blue')).toBe('LIGHTBLUE');
    expect(codeOf('Antique brass finish')).toBe('ANTIQUEBRA');
  });
});
