import { APP_TIME_ZONE } from '../../../shared/pipes/app-date.pipe';
import { formatMoney } from '../../../shared/pipes/money.pipe';
import { AccountNature, AccountRole, AccountType, ChartNode, ChequeStatus, PartyType, VoucherType } from '../data-access/accounts.models';
import { StatusVariant } from '../../../shared/components/status-badge/status-badge';

/** Today's date in Pakistan as yyyy-MM-dd (entry dates have no time zone). */
export function today(now: Date = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: APP_TIME_ZONE, year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
}

export const monthStart = (date: string) => `${date.slice(0, 7)}-01`;

/** First day of the July–June financial year the date falls in. */
export function fiscalYearStart(date: string): string {
  const [year, month] = date.split('-').map(Number);
  return `${month >= 7 ? year : year - 1}-07-01`;
}

/** The whole month before the one the date falls in. */
export function previousMonth(date: string): { from: string; to: string } {
  const [year, month] = date.split('-').map(Number);
  const last = new Date(Date.UTC(year, month - 1, 0)).toISOString().slice(0, 10);
  return { from: monthStart(last), to: last };
}

/** 1200 → "1,200.00 Dr", -50 → "50.00 Cr", 0 → "—". */
export function formatSide(balance: number | null | undefined): string {
  if (!balance) return '—';
  return `${formatMoney(Math.abs(balance), '', false)} ${balance > 0 ? 'Dr' : 'Cr'}`;
}

/** Amount for a table cell; zero is left blank. */
export const formatAmount = (value: number | null | undefined) => (value ? formatMoney(value, '', false) : '');

export interface VoucherKind {
  type: VoucherType;
  slug: string;
  label: string;
  hint: string;
  /** simple: one cash/bank account against lines · transfer: from → to · journal: free debits and credits. */
  form: 'simple' | 'transfer' | 'journal';
  /** simple only: money comes in (true) or goes out. */
  incoming?: boolean;
  money?: 'Cash' | 'Bank';
}

export const VOUCHER_KINDS: VoucherKind[] = [
  { type: 'CRV', slug: 'cash-receipt', label: 'Cash receipt', hint: 'Cash received from a customer or anyone else', form: 'simple', incoming: true, money: 'Cash' },
  { type: 'CPV', slug: 'cash-payment', label: 'Cash payment', hint: 'Cash paid to a vendor, worker or for an expense', form: 'simple', incoming: false, money: 'Cash' },
  { type: 'BRV', slug: 'bank-receipt', label: 'Bank receipt', hint: 'Money received in a bank account', form: 'simple', incoming: true, money: 'Bank' },
  { type: 'BPV', slug: 'bank-payment', label: 'Bank payment', hint: 'Money paid from a bank account', form: 'simple', incoming: false, money: 'Bank' },
  { type: 'CTV', slug: 'transfer', label: 'Cash / bank transfer', hint: 'Deposit, withdrawal or bank to bank', form: 'transfer' },
  { type: 'JV', slug: 'journal', label: 'Journal voucher', hint: 'Adjustments with free debits and credits', form: 'journal' },
  { type: 'OPN', slug: 'opening', label: 'Opening balances', hint: 'The other side goes to opening balances automatically', form: 'journal' },
];

/** Vouchers posted by the cheque register (module 04), not typed on the voucher screen. */
export const CHEQUE_VOUCHERS: { type: VoucherType; label: string; direction: 'received' | 'issued'; hint: string }[] = [
  { type: 'CQR', label: 'Cheque received', direction: 'received', hint: 'A customer\'s cheque, held until it clears' },
  { type: 'CQI', label: 'Cheque issued', direction: 'issued', hint: 'Our cheque to a vendor; the bank pays when it clears' },
];

/** Every voucher type a list can filter by. */
export const VOUCHER_TYPES: { type: VoucherType; label: string }[] = [...VOUCHER_KINDS, ...CHEQUE_VOUCHERS];

export const voucherLabel = (type: string) => VOUCHER_TYPES.find((k) => k.type === type)?.label ?? type;

export const CHEQUE_STATUSES: { status: ChequeStatus; label: string; variant: StatusVariant }[] = [
  { status: 'InHand', label: 'In hand', variant: 'info' },
  { status: 'Deposited', label: 'Deposited', variant: 'info' },
  { status: 'Issued', label: 'Issued', variant: 'info' },
  { status: 'Cleared', label: 'Cleared', variant: 'success' },
  { status: 'Bounced', label: 'Bounced', variant: 'danger' },
  { status: 'Endorsed', label: 'Endorsed', variant: 'neutral' },
  { status: 'Cancelled', label: 'Cancelled', variant: 'neutral' },
];

export const chequeStatus = (status: ChequeStatus) => CHEQUE_STATUSES.find((s) => s.status === status)!;

/** Still waiting for the bank. */
export const isChequePending = (status: ChequeStatus) => status === 'InHand' || status === 'Deposited' || status === 'Issued';

/** Days from `from` to `to` (yyyy-MM-dd); negative when `to` is earlier. */
export function daysBetween(from: string, to: string): number {
  return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000);
}

export const PARTY_TYPES: { type: PartyType; label: string }[] = [
  { type: 'Customer', label: 'Customer' },
  { type: 'Vendor', label: 'Vendor' },
  { type: 'ScrapBuyer', label: 'Scrap buyer' },
  { type: 'Contractor', label: 'Contractor / karigar' },
  { type: 'Employee', label: 'Employee' },
  { type: 'Other', label: 'Other' },
];

export const partyLabel = (type: PartyType) => PARTY_TYPES.find((t) => t.type === type)?.label ?? type;

/** "CostOfSales" → "Cost of sales". */
export const typeLabel = (type: string) => type.replace(/(?<!^)([A-Z])/g, (c) => ` ${c.toLowerCase()}`);

export interface TreeRow {
  node: ChartNode;
  hasChildren: boolean;
  expanded: boolean;
}

/** Visible rows of the chart: open branches only, or — while searching — every match with the groups above it. */
export function visibleRows(nodes: ChartNode[], expanded: ReadonlySet<string>, search: string, showInactive: boolean): TreeRow[] {
  const shown = showInactive ? nodes : nodes.filter((n) => n.isActive);
  const byId = new Map(shown.map((n) => [n.id, n]));
  const parents = new Set(shown.map((n) => n.parentId));
  const term = search.trim().toLowerCase();
  const keep = new Set<string>();
  if (term) {
    for (const n of shown) {
      if (!`${n.code} ${n.name} ${n.nameUr ?? ''}`.toLowerCase().includes(term)) continue;
      for (let c: ChartNode | undefined = n; c; c = c.parentId ? byId.get(c.parentId) : undefined) keep.add(c.id);
    }
  }
  const open = (n: ChartNode): boolean => {
    for (let p = n.parentId; p; p = byId.get(p)?.parentId ?? null) {
      if (!byId.has(p) || !expanded.has(p)) return false;
    }
    return true;
  };
  return shown
    .filter((n) => (term ? keep.has(n.id) : open(n)))
    .map((node) => ({ node, hasChildren: parents.has(node.id), expanded: !!term || expanded.has(node.id) }));
}

/** Lowest level of a group that can hold accounts directly (server: AccountNode.MinPostableLevel - 1). */
export const HEAD_MIN_LEVEL = 3;

/** Head kinds whose accounts are parties: a sub account there is created on the party form. */
export const PARTY_KIND: Partial<Record<AccountType, PartyType>> = {
  Customer: 'Customer', Vendor: 'Vendor', ScrapBuyer: 'ScrapBuyer', Contractor: 'Contractor', EmployeePayable: 'Employee', OtherParty: 'Other',
};

export interface HeadRow {
  node: ChartNode;
  path: string;
  accounts: number;
  groups: number;
}

/** Account heads: groups that can hold accounts, with their path and how many accounts and groups sit directly under them. */
export function headRows(nodes: ChartNode[]): HeadRow[] {
  const byId = new Map(nodes.map((n) => [n.id, n]));
  const pathOf = (n: ChartNode) => {
    const parts: string[] = [];
    for (let p = n.parentId ? byId.get(n.parentId) : undefined; p; p = p.parentId ? byId.get(p.parentId) : undefined) parts.unshift(p.name);
    return parts.join(' › ');
  };
  return nodes
    .filter((n) => !n.isPostable && n.level >= HEAD_MIN_LEVEL)
    .map((node) => ({
      node,
      path: pathOf(node),
      accounts: nodes.filter((c) => c.parentId === node.id && c.isPostable).length,
      groups: nodes.filter((c) => c.parentId === node.id && !c.isPostable).length,
    }));
}

export const NATURE_LABELS: Record<AccountNature, string> = { Asset: 'Assets', Liability: 'Liabilities', Equity: 'Equity', Income: 'Income', Expense: 'Expenses' };

export const ROLE_LABELS: Record<AccountRole, string> = {
  Category: 'Category', Control: 'Control', MainGroup: 'Main group', Group: 'Group', Account: 'Account',
};

/** The level a new child of this role gets, in eas-accounts order. */
export const NEXT_ROLE: Record<AccountRole, AccountRole[]> = {
  Category: ['Category', 'Control'], Control: ['MainGroup', 'Account'], MainGroup: ['Group', 'Account'], Group: ['Group', 'Account'], Account: [],
};

/** "Assets › Current assets › Receivables" for every node. */
export function chartPaths(nodes: ChartNode[]): Map<string, string> {
  const byId = new Map(nodes.map((n) => [n.id, n]));
  const paths = new Map<string, string>();
  const pathOf = (n: ChartNode): string => {
    const known = paths.get(n.id);
    if (known !== undefined) return known;
    const parent = n.parentId ? byId.get(n.parentId) : undefined;
    const path = parent ? (pathOf(parent) ? `${pathOf(parent)} › ${parent.name}` : parent.name) : '';
    paths.set(n.id, path);
    return path;
  };
  nodes.forEach(pathOf);
  return paths;
}

/** Ids of everything under a node (not the node itself). */
export function descendantIds(nodes: ChartNode[], id: string): Set<string> {
  const children = new Map<string, ChartNode[]>();
  for (const n of nodes) if (n.parentId) children.set(n.parentId, [...(children.get(n.parentId) ?? []), n]);
  const found = new Set<string>();
  const visit = (pid: string) => (children.get(pid) ?? []).forEach((c) => (found.add(c.id), visit(c.id)));
  visit(id);
  return found;
}
