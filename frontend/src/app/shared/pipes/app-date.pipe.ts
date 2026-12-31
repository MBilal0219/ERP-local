import { Pipe, PipeTransform } from '@angular/core';

/** The business day (today, prints, posting dates) stays Pakistan time whatever the display time zone is. */
export const APP_TIME_ZONE = 'Asia/Karachi';
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const STORAGE_KEY = 'eas_date_settings';

/** The company's General settings for showing dates (GET /api/settings/general). */
export interface DateSettings {
  dateFormat: string;
  timeZone: string;
  use12Hour: boolean;
}

export const DEFAULT_DATE_SETTINGS: DateSettings = { dateFormat: 'dd-MMM-yyyy', timeZone: APP_TIME_ZONE, use12Hour: true };

let current: DateSettings = readSaved();

function readSaved(): DateSettings {
  try {
    const saved = JSON.parse(globalThis.localStorage?.getItem(STORAGE_KEY) ?? 'null') as Partial<DateSettings> | null;
    return { ...DEFAULT_DATE_SETTINGS, ...saved };
  } catch {
    return DEFAULT_DATE_SETTINGS;
  }
}

export function dateSettings(): DateSettings {
  return current;
}

/** Applies the company's date settings and keeps them on this device, so the next start shows them before the API answers. */
export function applyDateSettings(settings: DateSettings): void {
  current = { ...DEFAULT_DATE_SETTINGS, ...settings };
  globalThis.localStorage?.setItem(STORAGE_KEY, JSON.stringify(current));
}

/**
 * Dates in the company's format and time zone (General settings); `withTime` adds the time, 24- or 12-hour.
 * `{{ row.at | appDate }}` → 29-Sep-2026 · `{{ row.at | appDate: true }}` → 29-Sep-2026 02:05 PM
 * Pure pipe: a changed setting shows after a reload, which the settings page does on save.
 */
@Pipe({ name: 'appDate' })
export class AppDatePipe implements PipeTransform {
  transform(value: string | Date | null | undefined, withTime = false): string {
    return formatAppDate(value, withTime);
  }
}

export function formatAppDate(value: string | Date | null | undefined, withTime = false, settings: DateSettings = current): string {
  if (!value) return '—';
  // A date-only value ("2026-12-29") is a calendar day, not an instant: never shift it through a time zone.
  const dateOnly = typeof value === 'string' ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(value) : null;
  if (dateOnly) return dayText(settings.dateFormat, +dateOnly[1], +dateOnly[2], +dateOnly[3]);

  const date = typeof value === 'string' ? new Date(value) : value;
  if (Number.isNaN(date.getTime())) return '—';
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone: settings.timeZone, day: 'numeric', month: 'numeric', year: 'numeric', hour: 'numeric', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(date);
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? 0);
  const day = dayText(settings.dateFormat, get('year'), get('month'), get('day'));
  return withTime ? `${day} ${timeText(get('hour') % 24, get('minute'), settings.use12Hour)}` : day;
}

const pad = (n: number) => String(n).padStart(2, '0');

// Fixed 3-letter months: ICU short month names differ between versions ("Sep" vs "Sept").
function dayText(format: string, year: number, month: number, day: number): string {
  return format.replace(/yyyy|MMM|MM|dd/g, (token) =>
    token === 'yyyy' ? String(year) : token === 'MMM' ? MONTHS[month - 1] : token === 'MM' ? pad(month) : pad(day));
}

function timeText(hour: number, minute: number, use12Hour: boolean): string {
  if (!use12Hour) return `${pad(hour)}:${pad(minute)}`;
  return `${pad(hour % 12 || 12)}:${pad(minute)} ${hour < 12 ? 'AM' : 'PM'}`;
}
