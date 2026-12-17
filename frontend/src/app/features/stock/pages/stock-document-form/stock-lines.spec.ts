import { BatchBalance } from '../../data-access/stock.api';
import { fifo } from './stock-lines';

const batches: BatchBalance[] = [
  { batchId: 'a', batchNo: 'LOT-A', receivedDate: '2026-12-01', unitCost: 1950, qty: 100, value: 195000 },
  { batchId: 'b', batchNo: 'LOT-B', receivedDate: '2026-12-05', unitCost: 2200, qty: 50, value: 110000 },
];

describe('fifo', () => {
  it('takes the oldest batch first and the rest from the next, each at its own cost', () => {
    const r = fifo(batches, 120);
    expect(r.parts.map((p) => [p.batchNo, p.qty, p.value])).toEqual([['LOT-A', 100, 195000], ['LOT-B', 20, 44000]]);
    expect(r.value).toBe(239000);
    expect(r.short).toBe(0);
  });

  it('reports what is missing', () => {
    expect(fifo(batches, 160).short).toBe(10);
  });

  it('takes only the chosen batch', () => {
    const r = fifo(batches, 30, 'b');
    expect(r.parts.map((p) => p.batchNo)).toEqual(['LOT-B']);
    expect(r.value).toBe(66000);
    expect(fifo(batches, 60, 'b').short).toBe(10);
  });

  it('gives the last of a batch exactly its remaining value', () => {
    const odd: BatchBalance[] = [{ batchId: 'c', batchNo: 'C', receivedDate: '2026-12-01', unitCost: 33.3333, qty: 3, value: 100 }];
    expect(fifo(odd, 3).value).toBe(100);
    expect(fifo(odd, 1).value).toBe(33.33);
  });
});
