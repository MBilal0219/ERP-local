import { cleanTender, MAX_TENDER, payment, pressKey } from './pos-pay';

describe('POS pay', () => {
  it('a walk-in cannot underpay, and pays now', () => {
    expect(payment(1711, '500', true, false)).toEqual({ short: 1211 });
    expect(payment(1711, '1710.99', true, false)).toEqual({ short: 0.01 });
    expect('problem' in payment(1711, '', true, true)).toBe(true);
  });

  it('receives the total, or what a customer gives up to the total', () => {
    expect(payment(1711, '', true, false)).toEqual({ received: 1711 });        // empty box: the exact total
    expect(payment(1711, '2000', true, false)).toEqual({ received: 1711 });    // change goes back
    expect(payment(1711, '500', false, false)).toEqual({ received: 500 });     // a customer: the rest on credit
    expect(payment(1711, '0', false, false)).toEqual({ received: 1711 });
    expect(payment(1711, '', false, true)).toEqual({ received: 0 });           // on credit
  });

  it('the keyboard and the pad take the same amounts', () => {
    expect(cleanTender('1,2a3.4.5')).toBe('123.45');
    let pad = '';
    for (const k of '9999999999999999') pad = pressKey(pad, k);
    expect(pad.length).toBe(MAX_TENDER);
    expect(cleanTender('9'.repeat(20))).toBe(pad);
    expect(pressKey('12.5', '.')).toBe('12.5');
    expect(pressKey('12.5', 'back')).toBe('12.');
  });
});
