import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { StockApi } from '../../../stock/data-access/stock.api';
import { MeasurementsApi } from '../../data-access/measurements.api';
import { ProductsApi } from '../../data-access/products.api';
import { ProductsSetupGuide } from './setup-guide';

describe('ProductsSetupGuide', () => {
  it('ticks each step from its data and counts only the needed ones', () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthStore, useValue: { permissions: signal(['Stock.View']) } },
        { provide: ProductsApi, useValue: { categories: () => of([]), variantAttributes: () => of([{ id: 'a' }]) } },
        { provide: MeasurementsApi, useValue: { list: () => of([]) } },
        { provide: StockApi, useValue: { stores: () => of([{ id: 's' }]) } },
      ],
    });
    const fixture = TestBed.createComponent(ProductsSetupGuide);
    fixture.componentRef.setInput('productCount', 0);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const badge = (title: string) =>
      [...el.querySelectorAll('li')].find((li) => li.querySelector('a')?.textContent?.trim() === title)?.querySelector('app-status-badge')?.textContent?.trim();

    expect(el.textContent).toContain('2 of 4 needed steps done');
    expect(badge('Units of measure')).toBe('Done');
    expect(badge('Categories')).toBe('To do');
    expect(badge('Stores')).toBe('Done');
    expect(badge('Measurement designer')).toBe('Optional');
    expect(badge('Colours & sizes')).toBe('Done');
    expect(badge('First product')).toBe('To do');
  });
});
