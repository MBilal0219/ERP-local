import { describe, expect, it } from 'vitest';
import { VOUCHER_KINDS } from '../../util/accounts.util';
import { buildLines, DraftLine, newLine } from './voucher-lines';

const kind = (type: string) => VOUCHER_KINDS.find((k) => k.type === type)!;
const line = (accountId: string | null, debit: number | null, credit: number | null = null): DraftLine => ({ ...newLine(), accountId, debit, credit });

describe('buildLines', () => {
  it('cash receipt debits cash with the total and credits every line', () => {
    expect(buildLines(kind('CRV'), 'cash', [line('ali', 100.1), line('sara', 200.2)])).toEqual({
      lines: [
        { accountId: 'cash', debit: 300.3, credit: 0, narration: null },
        { accountId: 'ali', debit: 0, credit: 100.1, narration: null },
        { accountId: 'sara', debit: 0, credit: 200.2, narration: null },
      ],
    });
  });

  it('bank payment debits the lines and credits the bank', () => {
    expect(buildLines(kind('BPV'), 'bank', [line('rent', 50)])).toEqual({
      lines: [{ accountId: 'rent', debit: 50, credit: 0, narration: null }, { accountId: 'bank', debit: 0, credit: 50, narration: null }],
    });
  });

  it('transfer moves money out of the first account', () => {
    expect(buildLines(kind('CTV'), 'cash', [line('bank', 75)])).toEqual({
      lines: [{ accountId: 'bank', debit: 75, credit: 0, narration: null }, { accountId: 'cash', debit: 0, credit: 75, narration: null }],
    });
  });

  it('journal must balance, opening need not', () => {
    const lines = [line('a', 10), line('b', null, 9)];
    expect(buildLines(kind('JV'), null, lines)).toEqual({ problem: 'Debit and credit must be equal.' });
    expect('lines' in buildLines(kind('OPN'), null, lines)).toBe(true);
  });

  it('explains what is missing and ignores empty rows', () => {
    expect(buildLines(kind('CRV'), 'cash', [line(null, null)])).toEqual({ problem: 'Add at least one line.' });
    expect(buildLines(kind('CRV'), 'cash', [line(null, 5)])).toEqual({ problem: 'Choose an account on every line.' });
    expect(buildLines(kind('CRV'), 'cash', [line('ali', null)])).toEqual({ problem: 'Enter an amount on every line.' });
    expect(buildLines(kind('CRV'), null, [line('ali', 5)])).toEqual({ problem: 'Choose the cash or bank account.' });
    expect(buildLines(kind('CTV'), 'cash', [line('cash', 5)])).toEqual({ problem: 'The same account is on both sides.' });
    expect('lines' in buildLines(kind('CRV'), 'cash', [line('ali', 5), line(null, null)])).toBe(true);
  });
});
