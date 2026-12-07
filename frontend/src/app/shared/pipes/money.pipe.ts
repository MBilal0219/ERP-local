import { Pipe, PipeTransform } from '@angular/core';

/**
 * Money (M00 §2.5): grouping + 2 decimals, PKR by default, minus sign for negatives.
 * Pair with `tabular-nums text-end` in templates (and `text-destructive` for negatives).
 * `{{ 1250000 | money }}` → PKR 1,250,000.00 · `{{ x | money: 'USD' : false }}` → 1,250,000.00
 */
@Pipe({ name: 'money' })
export class MoneyPipe implements PipeTransform {
  transform(value: number | string | null | undefined, currency = 'PKR', showCurrency = true): string {
    return formatMoney(value, currency, showCurrency);
  }
}

export function formatMoney(value: number | string | null | undefined, currency = 'PKR', showCurrency = true): string {
  if (value === null || value === undefined || value === '') return '—';
  const amount = typeof value === 'string' ? Number(value) : value;
  if (!Number.isFinite(amount)) return '—';
  const text = new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(Math.abs(amount));
  const signed = amount < 0 ? `-${text}` : text;
  return showCurrency ? `${currency} ${signed}` : signed;
}

/**
 * Whole units for dashboard cards ("PKR 1,250,000"): truncated, never rounded up; the exact value goes in a tooltip.
 * Compact (axes, small labels): 1.2M, 450K — also truncated (999,999 → 999.9K).
 */
export function formatWhole(value: number | null | undefined, currency = 'PKR'): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return '—';
  const text = new Intl.NumberFormat('en-US', { maximumFractionDigits: 0 }).format(Math.trunc(Math.abs(value)));
  return `${currency} ${value < 0 ? '-' : ''}${text}`;
}

export function formatCompact(value: number): string {
  const abs = Math.abs(value);
  const [div, unit] = abs >= 1e9 ? [1e9, 'B'] : abs >= 1e6 ? [1e6, 'M'] : abs >= 1e3 ? [1e3, 'K'] : [1, ''];
  const scaled = Math.trunc((abs / div) * 10) / 10;
  return `${value < 0 ? '-' : ''}${scaled}${unit}`;
}
