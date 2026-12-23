import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

/** The company's inventory switches (Inventory control). Off only hides a part; saved data stays. */
export interface InventorySettings {
  variantsEnabled: boolean;
  itemImageEnabled: boolean;
  alternateBarcodeEnabled: boolean;
  batchExpiryEnabled: boolean;
  /** A new batch of a batch-tracked item needs its expiry (only while batchExpiryEnabled). */
  expiryRequired: boolean;
}

export const DEFAULT_INVENTORY_SETTINGS: InventorySettings = {
  variantsEnabled: true, itemImageEnabled: true, alternateBarcodeEnabled: true, batchExpiryEnabled: true, expiryRequired: false,
};

@Injectable({ providedIn: 'root' })
export class InventorySettingsApi {
  private readonly http = inject(HttpClient);

  get(): Observable<InventorySettings> {
    return this.http.get<InventorySettings>('/api/products/settings');
  }

  save(body: InventorySettings): Observable<InventorySettings> {
    return this.http.put<InventorySettings>('/api/products/settings', body);
  }
}
