import { orderProgress } from './orders-list';

describe('orderProgress', () => {
  it('says how far an order has come', () => {
    expect(orderProgress({ status: 'Open', received: 0, expectedDate: null }).text).toBe('Waiting');
    expect(orderProgress({ status: 'Open', received: 0.96, expectedDate: null })).toEqual({ text: '96% received', variant: 'warning' });
    expect(orderProgress({ status: 'Open', received: 0, expectedDate: '2000-01-01' })).toEqual({ text: 'Late', variant: 'danger' });
    expect(orderProgress({ status: 'Closed', received: 0.5, expectedDate: '2000-01-01' }).text).toBe('Closed · 50% received');
    expect(orderProgress({ status: 'Closed', received: 1, expectedDate: null }).text).toBe('Received');
  });
});
