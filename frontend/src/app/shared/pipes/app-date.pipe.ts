import { Pipe, PipeTransform } from '@angular/core';

export const APP_TIME_ZONE = 'Asia/Karachi';
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/**
 * Dates as dd-MMM-yyyy in Asia/Karachi (M00 §2). `withTime` adds HH:mm.
 * `{{ row.at | appDate }}` → 29-Sep-2026 · `{{ row.at | appDate: true }}` → 29-Sep-2026 14:05
 */
@Pipe({ name: 'appDate' })
export class AppDatePipe implements PipeTransform {
  transform(value: string | Date | null | undefined, withTime = false): string {
    return formatAppDate(value, withTime);
  }
}

export function formatAppDate(value: string | Date | null | undefined, withTime = false): string {
  if (!value) return '—';
  const date = typeof value === 'string' ? new Date(value) : value;
  if (Number.isNaN(date.getTime())) return '—';
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone: APP_TIME_ZONE, day: '2-digit', month: 'numeric', year: 'numeric',
    ...(withTime ? { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' as const } : {}),
  }).formatToParts(date);
  const get = (type: string) => parts.find((p) => p.type === type)?.value ?? '';
  // Fixed 3-letter months: ICU short month names differ between versions ("Sep" vs "Sept").
  const day = `${get('day')}-${MONTHS[Number(get('month')) - 1]}-${get('year')}`;
  return withTime ? `${day} ${get('hour')}:${get('minute')}` : day;
}
