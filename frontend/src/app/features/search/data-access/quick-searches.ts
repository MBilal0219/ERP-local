import { today } from '../../accounts/util/accounts.util';
import { SearchFilters } from './search.api';

/** Ready searches, one click each: what a shop asks for every day. Dates are worked out when picked. */
export interface QuickSearch {
  label: string;
  icon: string;
  filters: () => SearchFilters;
}

function weekStart(): string {
  const d = new Date(`${today()}T00:00:00`);
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7));   // Monday
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

export const QUICK_SEARCHES: QuickSearch[] = [
  { label: 'Unpaid invoices', icon: 'lucideReceipt', filters: () => ({ kind: 'sales', due: 'Unpaid' }) },
  { label: 'Overdue invoices', icon: 'lucideClock', filters: () => ({ kind: 'sales', due: 'Overdue' }) },
  { label: 'Bills to pay', icon: 'lucideShoppingCart', filters: () => ({ kind: 'purchases', due: 'Unpaid' }) },
  { label: "Today's sales", icon: 'lucideCalendarDays', filters: () => ({ kind: 'sales', from: today(), to: today() }) },
  { label: 'Drafts', icon: 'lucideFilePen', filters: () => ({ status: 'Draft' }) },
  { label: 'Made by me this week', icon: 'lucideUserCheck', filters: () => ({ mine: true, from: weekStart(), to: today() }) },
];
