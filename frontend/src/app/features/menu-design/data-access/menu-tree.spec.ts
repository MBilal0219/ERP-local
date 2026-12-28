import { MenuLayout } from './menu-design.models';
import {
  addFolder, addPage, indent, moveBlock, moveDown, moveInto, moveUp, outdent, problemOf, removeBlock, toLayout, toRows,
} from './menu-tree';

const LAYOUT: MenuLayout = {
  sections: [
    { id: 's1', label: 'Sales', icon: 'lucideShoppingCart', items: [{ type: 'page', key: 'sales.invoices' }, { type: 'page', key: 'sales.receivables', label: 'Customer payments' }] },
    {
      id: 's2', label: 'Accounts', items: [
        { type: 'folder', id: 'f1', label: 'Cash & bank', icon: 'lucideLandmark', items: [{ type: 'page', key: 'accounts.cheques' }, { type: 'page', key: 'accounts.cash-bank' }] },
        { type: 'page', key: 'accounts.ledger' },
      ],
    },
  ],
  hidden: ['admin.audit'],
};

const shape = (rows: { uid: string; depth: number }[]) => rows.map((r) => `${'  '.repeat(r.depth)}${r.uid}`);

describe('menu tree', () => {
  const rows = toRows(LAYOUT);

  it('keeps a section icon, and leaves it off a section that has none', () => {
    const back = toLayout(rows, LAYOUT.hidden);
    expect(back.sections[0].icon).toBe('lucideShoppingCart');
    expect('icon' in back.sections[1]).toBe(false);
  });

  it('round-trips a layout through rows', () => {
    expect(shape(rows)).toEqual(['s1', '  p:sales.invoices', '  p:sales.receivables', 's2', '  f1', '    p:accounts.cheques', '    p:accounts.cash-bank', '  p:accounts.ledger']);
    expect(toLayout(rows, LAYOUT.hidden)).toEqual(LAYOUT);
  });

  it('drops a page into a folder when the pointer goes right, and refuses a folder inside a folder', () => {
    const moved = moveBlock(rows, 1, 'p:accounts.cash-bank', 2);   // Sales invoices → into Cash & bank
    expect(shape(moved.rows!)).toContain('    p:sales.invoices');

    const withSecond = addFolder(rows, 's2', 'Reports').rows!;
    const second = withSecond.findIndex((r) => r.label === 'Reports');
    const nested = moveBlock(withSecond, second, 'p:accounts.cash-bank', 2);
    expect(nested.rows!.find((r) => r.label === 'Reports')!.depth).toBe(1);   // clamped: folders stay on level 1
    expect(problemOf(nested.rows!)).toBeNull();
  });

  it('moves a folder with its pages', () => {
    const moved = moveBlock(rows, 4, 'p:sales.invoices', 1);
    expect(shape(moved.rows!).slice(0, 4)).toEqual(['s1', '  f1', '    p:accounts.cheques', '    p:accounts.cash-bank']);
  });

  it('keeps a non-section from going above the first section', () => {
    expect(moveBlock(rows, 1, 's1', 1).error).toBe('Put it inside a section.');
  });

  it('moves with the keyboard: up, down, in and out', () => {
    expect(shape(moveUp(rows, 2).rows!).slice(1, 3)).toEqual(['  p:sales.receivables', '  p:sales.invoices']);
    expect(moveUp(rows, 0).error).toBeTruthy();
    // The last page of a folder moving down steps out of it.
    expect(shape(moveDown(rows, 6).rows!).slice(4, 8)).toEqual(['  f1', '    p:accounts.cheques', '  p:accounts.ledger', '  p:accounts.cash-bank']);
    expect(indent(rows, 7).rows![7].depth).toBe(2);   // Ledger goes into Cash & bank
    expect(indent(rows, 1).error).toBe('Put a folder above it first.');
    expect(shape(outdent(rows, 5).rows!).slice(4)).toEqual(['  f1', '    p:accounts.cash-bank', '  p:accounts.cheques', '  p:accounts.ledger']);
  });

  it('adds pages once and into the chosen place; removing a folder gives its pages back', () => {
    expect(addPage(rows, 'sales.invoices', 's1').error).toBeTruthy();
    expect(shape(addPage(rows, 'accounts.trial-balance', 'f1').rows!)[7]).toBe('    p:accounts.trial-balance');
    const removed = removeBlock(rows, 4);
    expect(removed.pages).toEqual(['accounts.cheques', 'accounts.cash-bank']);
    expect(shape(removed.rows)).toEqual(['s1', '  p:sales.invoices', '  p:sales.receivables', 's2', '  p:accounts.ledger']);
    expect(shape(moveInto(rows, 7, 'f1').rows!)[7]).toBe('    p:accounts.ledger');
  });
});
