import { StatDelta } from '../../../shared/components/stat-card/stat-card';
import { formatCompact, formatWhole } from '../../../shared/pipes/money.pipe';
import { AccountsDashboard } from '../../accounts/data-access/accounts.models';
import { fiscalYearStart, monthStart, previousMonth } from '../../accounts/util/accounts.util';

/** One problem rule from the books, with the action that fixes it. */
export interface Attention {
  icon: string;
  title: string;
  fact: string;
  action: string;
  link: string;
  /** true = act today; false = worth a look */
  urgent: boolean;
}

/** Every open problem, most urgent first. Shared by the "Needs attention" list and the insight card. */
export function attentionItems(d: AccountsDashboard, canPost: boolean, period = 'this month'): Attention[] {
  const s = d.summary;
  const list: Attention[] = [];
  if (d.overCreditLimit > 0) {
    list.push({
      icon: 'lucideUserX', title: 'Over credit limit', fact: `${d.overCreditLimit} ${d.overCreditLimit === 1 ? 'party' : 'parties'}`,
      urgent: true, action: 'Review parties', link: '/app/accounts/chart/parties',
    });
  }
  if (s.chequesInHand > 0) {
    list.push({
      icon: 'lucideReceiptText', title: 'Cheques in hand', fact: formatWhole(s.chequesInHand), urgent: true,
      action: canPost ? 'Deposit' : 'View', link: canPost ? '/app/accounts/transactions/vouchers/new/transfer' : '/app/accounts/chart',
    });
  }
  if (s.monthProfit < 0) {
    list.push({
      icon: 'lucideTrendingDown', title: `Loss ${period}`, fact: formatWhole(s.monthProfit), urgent: true,
      action: 'Profit and loss', link: '/app/accounts/reports/profit-and-loss',
    });
  }
  const liquid = s.cash + s.bank;
  if (s.payable > 0 && s.payable > liquid) {
    list.push({
      icon: 'lucideScale', title: 'Payables above cash & bank', fact: `${formatWhole(s.payable)} vs ${formatWhole(liquid)}`,
      urgent: false, action: 'Balance sheet', link: '/app/accounts/reports/balance-sheet',
    });
  }
  if (s.todayVouchers === 0 && canPost) {
    list.push({
      icon: 'lucideFileWarning', title: 'No vouchers today', fact: '0 posted', urgent: false,
      action: 'Post one', link: '/app/accounts/transactions/vouchers',
    });
  }
  return list;
}

/**
 * Change of `now` against `was` (dashboard-design: a tiny or empty base reads "was X", never a wild percentage).
 * `higherIsBetter` false flips good and bad (costs).
 */
export function deltaOf(now: number, was: number, baseline: string, higherIsBetter = true): StatDelta | null {
  if (now === 0 && was === 0) return null;
  if (now === was) return { text: 'No change', direction: 'flat', tone: 'neutral', baseline };
  const direction = now > was ? 'up' : 'down';
  const good = (direction === 'up') === higherIsBetter;
  if (was <= 0 || now < 0) {
    return { text: `was ${formatCompact(was)}`, direction, tone: was === 0 ? 'neutral' : good ? 'good' : 'bad', baseline };
  }
  const pct = Math.trunc(((now - was) / was) * 1000) / 10;
  return { text: `${Math.abs(pct)}%`, direction, tone: good ? 'good' : 'bad', baseline };
}

/** "1–7 Nov", "28 Nov – 4 Dec" or "1 Jul 2025 – 17 Jun 2026": a period in as few words as it needs. */
export function dayRange(from: string, to: string): string {
  const a = new Date(`${from}T00:00:00`);
  const b = new Date(`${to}T00:00:00`);
  const month = (d: Date) => d.toLocaleString('en-US', { month: 'short' });
  if (a.getFullYear() !== b.getFullYear()) return `${a.getDate()} ${month(a)} ${a.getFullYear()} – ${b.getDate()} ${month(b)} ${b.getFullYear()}`;
  if (a.getMonth() !== b.getMonth()) return `${a.getDate()} ${month(a)} – ${b.getDate()} ${month(b)}`;
  return a.getDate() === b.getDate() ? `${a.getDate()} ${month(b)}` : `${a.getDate()}–${b.getDate()} ${month(b)}`;
}

export type PeriodPreset = 'month' | 'last' | 'quarter' | 'year' | 'custom';

export interface DashboardPeriod {
  preset: PeriodPreset;
  from: string;
  to: string;
}

export const PERIOD_PRESETS: { value: Exclude<PeriodPreset, 'custom'>; label: string }[] = [
  { value: 'month', label: 'This month' },
  { value: 'last', label: 'Last month' },
  { value: 'quarter', label: 'This quarter' },
  { value: 'year', label: 'This year' },
];

/** The dates of a preset, as of `day` (yyyy-MM-dd). "This year" is the financial year (July–June). */
export function presetPeriod(preset: Exclude<PeriodPreset, 'custom'>, day: string): DashboardPeriod {
  switch (preset) {
    case 'month':
      return { preset, from: monthStart(day), to: day };
    case 'last':
      return { preset, ...previousMonth(day) };
    case 'quarter': {
      const month = Number(day.slice(5, 7));
      const first = String(month - ((month - 1) % 3)).padStart(2, '0');
      return { preset, from: `${day.slice(0, 4)}-${first}-01`, to: day };
    }
    case 'year':
      return { preset, from: fiscalYearStart(day), to: day };
  }
}

/** What a headline number covers: "this month", "last month", "1 Jul – 18 Dec" … */
export function periodLabel(p: DashboardPeriod): string {
  const preset = PERIOD_PRESETS.find((x) => x.value === p.preset);
  return preset ? preset.label.toLowerCase() : dayRange(p.from, p.to);
}

export function monthShort(month: string): string {
  return new Date(`${month}T00:00:00`).toLocaleString('en-US', { month: 'short' });
}

export function monthLong(month: string): string {
  return new Date(`${month}T00:00:00`).toLocaleString('en-US', { month: 'long', year: 'numeric' });
}

/** Up to two letters for a letter avatar. */
export function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  return ((parts[0]?.[0] ?? '') + (parts.length > 1 ? parts[parts.length - 1][0] : parts[0]?.[1] ?? '')).toUpperCase() || '?';
}

/**
 * Smooth SVG path through points that never overshoots between them (monotone cubic, Fritsch–Carlson),
 * so a money line never dips below zero where no month did.
 */
export function smoothPath(points: { x: number; y: number }[]): string {
  const n = points.length;
  if (n === 0) return '';
  if (n === 1) return `M${points[0].x},${points[0].y}`;
  const dx: number[] = [];
  const slope: number[] = [];
  for (let i = 0; i < n - 1; i++) {
    dx.push(points[i + 1].x - points[i].x);
    slope.push((points[i + 1].y - points[i].y) / dx[i]);
  }
  const t: number[] = [slope[0]];
  for (let i = 1; i < n - 1; i++) {
    t.push(slope[i - 1] * slope[i] <= 0 ? 0 : (slope[i - 1] + slope[i]) / 2);
  }
  t.push(slope[n - 2]);
  for (let i = 0; i < n - 1; i++) {
    if (slope[i] === 0) {
      t[i] = 0;
      t[i + 1] = 0;
      continue;
    }
    const a = t[i] / slope[i];
    const b = t[i + 1] / slope[i];
    const h = a * a + b * b;
    if (h > 9) {
      const k = 3 / Math.sqrt(h);
      t[i] = k * a * slope[i];
      t[i + 1] = k * b * slope[i];
    }
  }
  let d = `M${points[0].x},${points[0].y}`;
  for (let i = 0; i < n - 1; i++) {
    const p = points[i];
    const q = points[i + 1];
    const h = dx[i] / 3;
    d += ` C${p.x + h},${p.y + t[i] * h} ${q.x - h},${q.y - t[i + 1] * h} ${q.x},${q.y}`;
  }
  return d;
}
