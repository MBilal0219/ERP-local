import { describe, expect, it } from 'vitest';
import { ChartNode } from '../data-access/accounts.models';
import { fiscalYearStart, formatSide, monthStart, previousMonth, today, typeLabel, visibleRows } from './accounts.util';

const node = (id: string, parentId: string | null, name: string, over: Partial<ChartNode> = {}): ChartNode => ({
  id, parentId, name, code: id, level: 1, nameUr: null, description: null, nature: 'Asset', type: 'General', isPostable: false, isSystem: false,
  isActive: true, isFrozen: false, partyId: null, balance: 0,
  role: 'Account', isControl: false, balanceType: 'None', isCoaItem: true, details: null, ...over,
});

describe('accounts dates', () => {
  it('uses the Pakistan day, not the UTC one', () => {
    expect(today(new Date('2026-11-30T20:30:00Z'))).toBe('2026-12-01');
  });
  it('month, previous month and July–June year', () => {
    expect(monthStart('2026-11-30')).toBe('2026-11-01');
    expect(previousMonth('2026-03-15')).toEqual({ from: '2026-02-01', to: '2026-02-28' });
    expect(previousMonth('2026-01-02')).toEqual({ from: '2025-12-01', to: '2025-12-31' });
    expect(fiscalYearStart('2026-06-30')).toBe('2025-07-01');
    expect(fiscalYearStart('2026-07-01')).toBe('2026-07-01');
  });
});

describe('formatting', () => {
  it('shows the side of a balance', () => {
    expect(formatSide(1200)).toBe('1,200.00 Dr');
    expect(formatSide(-50.5)).toBe('50.50 Cr');
    expect(formatSide(0)).toBe('—');
  });
  it('spells account types', () => expect(typeLabel('CostOfSales')).toBe('Cost of sales'));
});

describe('visibleRows', () => {
  const nodes = [node('1', null, 'Assets'), node('1-01', '1', 'Cash'), node('1-01-0001', '1-01', 'Main cash', { isPostable: true }), node('1-02', '1', 'Old', { isActive: false })];
  const ids = (expanded: string[], search = '', inactive = false) => visibleRows(nodes, new Set(expanded), search, inactive).map((r) => r.node.id);

  it('shows only open branches', () => {
    expect(ids([])).toEqual(['1']);
    expect(ids(['1'])).toEqual(['1', '1-01']);
    expect(ids(['1-01'])).toEqual(['1']);   // open inside a closed parent
  });
  it('a search shows matches with their groups, wherever they are', () => {
    expect(ids([], 'main')).toEqual(['1', '1-01', '1-01-0001']);
  });
  it('hides inactive accounts unless asked', () => {
    expect(ids(['1'], '', true)).toEqual(['1', '1-01', '1-02']);
  });
});
