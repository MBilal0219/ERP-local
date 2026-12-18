import { scanTitle } from '../../../features/products/data-access/variants';
import { drawCode, drawError, isSquare, logoSide, MAX_LOGO_PERCENT } from './barcode-render';

describe('barcode rendering (module 06b)', () => {
  it('sizes the logo pad by area and never past the 20% cap', () => {
    expect(logoSide(16)).toBeCloseTo(0.4, 5);
    expect(logoSide(MAX_LOGO_PERCENT)).toBeCloseTo(Math.sqrt(0.2), 5);
    expect(logoSide(50)).toBeCloseTo(Math.sqrt(0.2), 5);
    expect(logoSide(-1)).toBe(0);
  });

  it('knows square codes', () => {
    expect(isSquare('QrCode')).toBe(true);
    expect(isSquare('DataMatrix')).toBe(true);
    expect(isSquare('Code128')).toBe(false);
  });

  it('draws a Code 128 and a QR code as SVG sized by its viewBox', async () => {
    const line = await drawCode('MM-H-050-RED-12', 'Code128');
    expect(line.svg.startsWith('<svg')).toBe(true);
    expect(line.svg).toContain('viewBox');
    expect(line.width).toBeGreaterThan(line.height);
    const qr = await drawCode('https://eas.local/i/TAP-1', 'QrCode', true);
    expect(qr.width).toBe(qr.height);
  });

  it('refuses a value that does not fit the type, with a short message', async () => {
    await expect(drawCode('12AB', 'Ean13')).rejects.toBeTruthy();
    expect(drawError(new Error('bwipp.ean13badCharacter#4: EAN-13 must contain only digits'))).toBe('EAN-13 must contain only digits');
  });

  it('names a scan with its colour and pack', () => {
    const hit = { productId: 'p', productName: 'Mixer tap', variantId: 'v', sku: 'TAP', variantName: 'Red', isDefault: false };
    expect(scanTitle(hit)).toBe('Mixer tap · Red');
    expect(scanTitle({ ...hit, variantName: null, productUnitId: 'u', unitCode: 'DOZEN', qty: 12 })).toBe('Mixer tap · DOZEN');
  });
});
