import { PostLine } from '../../data-access/accounts.models';
import { VoucherKind } from '../../util/accounts.util';

/** One row on the form. Simple and transfer forms keep the amount in `debit`. */
export interface DraftLine {
  key: number;
  accountId: string | null;
  debit: number | null;
  credit: number | null;
  narration: string;
}

let nextKey = 1;
export const newLine = (): DraftLine => ({ key: nextKey++, accountId: null, debit: null, credit: null, narration: '' });

const round = (value: number) => Math.round(value * 100) / 100;

export function sumLines(lines: DraftLine[]): { debit: number; credit: number } {
  return { debit: round(lines.reduce((s, l) => s + (l.debit ?? 0), 0)), credit: round(lines.reduce((s, l) => s + (l.credit ?? 0), 0)) };
}

/** Turns the form into debits and credits, or says what is missing. The server checks everything again. */
export function buildLines(kind: VoucherKind, moneyAccountId: string | null, drafts: DraftLine[]): { lines: PostLine[] } | { problem: string } {
  const used = drafts.filter((l) => l.accountId || l.debit || l.credit);
  if (used.length === 0) return { problem: 'Add at least one line.' };
  if (used.some((l) => !l.accountId)) return { problem: 'Choose an account on every line.' };
  if (used.some((l) => !(l.debit || l.credit))) return { problem: 'Enter an amount on every line.' };
  const note = (l: DraftLine) => l.narration.trim() || null;

  if (kind.form === 'journal') {
    const lines = used.map((l) => ({ accountId: l.accountId!, debit: round(l.debit ?? 0), credit: round(l.credit ?? 0), narration: note(l) }));
    const { debit, credit } = sumLines(used);
    if (kind.type !== 'OPN' && debit !== credit) return { problem: 'Debit and credit must be equal.' };
    return { lines };
  }

  if (!moneyAccountId) return { problem: kind.form === 'transfer' ? 'Choose the account the money leaves.' : 'Choose the cash or bank account.' };
  if (used.some((l) => l.accountId === moneyAccountId)) return { problem: 'The same account is on both sides.' };
  const total = sumLines(used).debit;
  const incoming = kind.incoming === true;
  const others = used.map((l) => ({ accountId: l.accountId!, debit: incoming ? 0 : round(l.debit!), credit: incoming ? round(l.debit!) : 0, narration: note(l) }));
  const money = { accountId: moneyAccountId, debit: incoming ? total : 0, credit: incoming ? 0 : total, narration: null };
  return { lines: incoming ? [money, ...others] : [...others, money] };
}
