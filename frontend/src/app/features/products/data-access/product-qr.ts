/** What a scan of a product's system QR reads (eas-accounts item master: item id, code, barcode, name as JSON). */
export function systemQr(p: { id: string; sku: string; name: string }, barcode: string | null = null): string {
  return JSON.stringify({ itemId: p.id, itemCode: p.sku, barcode: barcode ?? p.sku, itemName: p.name });
}
