import { dateToIso, formatPickerDate, formatTypedDate, isoToDate, parseTypedDate } from './date-picker';

describe('date picker helpers', () => {
  const today = new Date(2026, 11, 17);
  const iso = (text: string) => {
    const d = parseTypedDate(text, today);
    return d ? dateToIso(d) : null;
  };

  it('reads the ways people type a date, day first', () => {
    expect(iso('5/1/2027')).toBe('2027-01-05');
    expect(iso('05-01-27')).toBe('2027-01-05');
    expect(iso('5.1.2027')).toBe('2027-01-05');
    expect(iso('5 jan 2027')).toBe('2027-01-05');
    expect(iso('05-Jan-2027')).toBe('2027-01-05');
    expect(iso('5 january')).toBe('2026-01-05');
    expect(iso('5/1')).toBe('2026-01-05');
    expect(iso('5')).toBe('2026-12-05');
    expect(iso('05012027')).toBe('2027-01-05');
    expect(iso('050127')).toBe('2027-01-05');
    expect(iso('2027-01-05')).toBe('2027-01-05');
  });

  it('refuses days that do not exist and text that is not a date', () => {
    expect(iso('31/2/2026')).toBeNull();
    expect(iso('13/13/2026')).toBeNull();
    expect(iso('5 foo 2026')).toBeNull();
    expect(iso('abc')).toBeNull();
    expect(iso('')).toBeNull();
  });

  it('formats and converts without a time zone shift', () => {
    const d = isoToDate('2026-03-01')!;
    expect(formatPickerDate(d)).toBe('01-Mar-2026');
    expect(formatTypedDate(d)).toBe('01/03/2026');
    expect(dateToIso(d)).toBe('2026-03-01');
    expect(isoToDate('')).toBeUndefined();
  });
});
