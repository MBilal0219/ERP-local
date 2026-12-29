import { Injectable } from '@angular/core';
import { PriceList, ReturnableSaleLine } from './sales.api';

/** A line as both screens hold it: the POS bill and the table form. Rate is per the line's unit. */
export interface CarriedLine {
  productId: string;
  /** '' = the product's default variant. */
  variantId: string;
  productUnitId: string;
  qty: number;
  rate: number;
  isReturn: boolean;
  src: ReturnableSaleLine | null;
}

/** An unsaved bill moving between the POS screen and the table form. */
export interface CarriedBill {
  customerPartyId: string | null;
  storeId: string;
  priceList: PriceList;
  lines: CarriedLine[];
}

/** Hands an unsaved bill from one sale screen to the other: put before navigating, take once on arrival. */
@Injectable({ providedIn: 'root' })
export class SaleCarry {
  private bill: CarriedBill | null = null;

  put(bill: CarriedBill): void {
    this.bill = bill;
  }

  take(): CarriedBill | null {
    const bill = this.bill;
    this.bill = null;
    return bill;
  }
}
