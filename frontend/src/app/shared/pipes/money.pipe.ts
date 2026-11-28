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
