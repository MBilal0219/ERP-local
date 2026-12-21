import { describe, expect, it } from 'vitest';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { DataGrid } from './data-grid';
import { ColDef } from './grid-column';

interface Item { id: string; name: string; qty: number }

@Component({
  imports: [DataGrid],
  template: `<app-data-grid search selectable [rows]="rows()" [columns]="columns" [rowId]="rowId" [pageSize]="pageSize()"
    (selectionChange)="chosen.set($event)" />`,
})
class Host {
  readonly rows = signal<Item[]>([
    { id: 'a', name: 'Mora', qty: 5 },
    { id: 'b', name: 'Nozzle', qty: 12 },
    { id: 'c', name: 'Brass rod', qty: 1 },
  ]);
  readonly pageSize = signal(50);
  readonly chosen = signal<Item[]>([]);
  readonly rowId = ({ data }: { data: Item }) => data.id;
  readonly columns: ColDef<Item>[] = [
    { headerName: 'Name', field: 'name' },
    { headerName: 'Qty', field: 'qty', type: 'rightAligned', valueFormatter: ({ value }) => `${value} pcs` },
  ];
}

async function render() {
  const fixture = TestBed.createComponent(Host);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  const names = () => [...root.querySelectorAll('tbody tr')].map((tr) => tr.querySelectorAll('td')[1]?.textContent?.trim());
  return { fixture, root, names };
}

describe('DataGrid', () => {
  it('shows formatted values and sorts by a header click, up then down', async () => {
    const { fixture, root, names } = await render();
    expect(names()).toEqual(['Mora', 'Nozzle', 'Brass rod']);
    expect(root.querySelector('tbody tr td:last-child')?.textContent?.trim()).toBe('5 pcs');

    const qty = [...root.querySelectorAll('thead button')].find((b) => b.textContent?.includes('Qty')) as HTMLButtonElement;
    qty.click();
    await fixture.whenStable();
    expect(names()).toEqual(['Brass rod', 'Mora', 'Nozzle']);
    qty.click();
    await fixture.whenStable();
    expect(names()).toEqual(['Nozzle', 'Mora', 'Brass rod']);
  });

  it('searches the shown text and pages a long list', async () => {
    const { fixture, root, names } = await render();
    const box = root.querySelector('input[type=search]') as HTMLInputElement;
    box.value = '12 pcs';
    box.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(names()).toEqual(['Nozzle']);

    box.value = '';
    box.dispatchEvent(new Event('input'));
    fixture.componentInstance.pageSize.set(2);
    await fixture.whenStable();
    expect(names()).toEqual(['Mora', 'Nozzle']);
    expect(root.textContent).toContain('0 of 3 row(s) selected');
    const next = [...root.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Next') as HTMLButtonElement;
    next.click();
    await fixture.whenStable();
    expect(names()).toEqual(['Brass rod']);
    expect(next.disabled).toBe(true);
  });

  it('hands out the chosen rows', async () => {
    const { fixture, root } = await render();
    (root.querySelectorAll('tbody hlm-checkbox button')[1] as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(fixture.componentInstance.chosen().map((r) => r.id)).toEqual(['b']);
  });
});
