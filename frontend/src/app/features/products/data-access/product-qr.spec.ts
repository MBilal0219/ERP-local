import { systemQr } from './product-qr';

describe('systemQr', () => {
  it('carries the id, code, barcode and name a scan needs', () => {
    expect(JSON.parse(systemQr({ id: 'p1', sku: 'ITM-00001', name: 'Brass rod' }))).toEqual(
      { itemId: 'p1', itemCode: 'ITM-00001', barcode: 'ITM-00001', itemName: 'Brass rod' });
    expect(JSON.parse(systemQr({ id: 'p1', sku: 'X', name: 'Y' }, '123')).barcode).toBe('123');
  });
});
