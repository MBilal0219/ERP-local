import { thanLengths } from './product-form';

describe('thanLengths', () => {
  it('reads lengths split by commas or spaces and drops the rest', () => {
    expect(thanLengths('70, 72.5 68')).toEqual([70, 72.5, 68]);
    expect(thanLengths(' , 0, -3, abc, 40 ')).toEqual([40]);
    expect(thanLengths('')).toEqual([]);
  });
});
