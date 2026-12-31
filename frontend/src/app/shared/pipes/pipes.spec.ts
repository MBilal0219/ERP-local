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
    expect(formatAppDate('2026-09-29T20:30:00Z', true)).toBe('30-Sep-2026 01:30 AM');
  });

  it('keeps a date-only value on its calendar day in any time zone', () => {
    expect(formatAppDate('2026-12-29', false, { dateFormat: 'dd-MMM-yyyy', timeZone: 'America/Los_Angeles', use12Hour: false })).toBe('29-Dec-2026');
  });

  it.each([
    ['dd/MM/yyyy', '05/01/2026'], ['MM/dd/yyyy', '01/05/2026'], ['yyyy-MM-dd', '2026-01-05'], ['dd MMM yyyy', '05 Jan 2026'], ['dd.MM.yyyy', '05.01.2026'],
  ])('follows the %s format', (dateFormat, expected) =>
    expect(formatAppDate('2026-01-05', false, { dateFormat, timeZone: 'Asia/Karachi', use12Hour: false })).toBe(expected));

  it('shows 12-hour time and another time zone when set', () => {
    const s = { dateFormat: 'dd-MMM-yyyy', timeZone: 'Asia/Karachi', use12Hour: true };
    expect(formatAppDate('2026-09-29T20:30:00Z', true, s)).toBe('30-Sep-2026 01:30 AM');
    expect(formatAppDate('2026-09-29T07:00:00Z', true, s)).toBe('29-Sep-2026 12:00 PM');
    expect(formatAppDate('2026-09-29T19:00:00Z', true, s)).toBe('30-Sep-2026 12:00 AM');
    expect(formatAppDate('2026-09-29T20:30:00Z', true, { ...s, timeZone: 'Europe/London', use12Hour: false })).toBe('29-Sep-2026 21:30');
  });

  it('shows a dash for empty or invalid values', () => {
    expect(formatAppDate(null)).toBe('—');
    expect(formatAppDate('nope')).toBe('—');
  });
});
