import { formatAppDate } from './app-date.pipe';
import { formatMoney } from './money.pipe';

describe('formatMoney (PKR default, 2 decimals, minus sign)', () => {
  it.each([
    [1250000, 'PKR 1,250,000.00'],
    [-500.5, 'PKR -500.50'],
    ['1234.567', 'PKR 1,234.57'],
    [null, '—'],
    ['abc', '—'],
  ])('%s → %s', (value, expected) => expect(formatMoney(value as number | string | null)).toBe(expected));

  it('can omit the currency or use another one', () => {
    expect(formatMoney(10, 'USD')).toBe('USD 10.00');
    expect(formatMoney(10, 'PKR', false)).toBe('10.00');
  });
});

describe('formatAppDate (dd-MMM-yyyy, Asia/Karachi)', () => {
  it('formats in Pakistan time, crossing midnight correctly', () => {
    expect(formatAppDate('2026-09-29T20:30:00Z')).toBe('30-Sep-2026');   // 01:30 PKT next day
    expect(formatAppDate('2026-09-29T20:30:00Z', true)).toBe('30-Sep-2026 01:30');
  });

  it('shows a dash for empty or invalid values', () => {
    expect(formatAppDate(null)).toBe('—');
    expect(formatAppDate('nope')).toBe('—');
  });
});
