import { effect, Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of, throwError } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ResourceState } from './resource-state';

describe('ResourceState', () => {
  it('refresh inside an effect fetches once: the answer does not re-run the effect', async () => {
    const state = new ResourceState<number>();
    let runs = 0;
    effect(() => void state.refresh(of(++runs)), { injector: TestBed.inject(Injector) });
    for (let i = 0; i < 3; i++) {
      TestBed.tick();
      await Promise.resolve();
      await new Promise((r) => setTimeout(r));
    }
    expect(runs).toBe(1);
    expect(state.data()).toBe(1);
  });

  type Row = { id: string; v: number };
  const rows = (...r: Row[]) => r;

  it('a live change swaps in only the named rows: changed ones in place, new ones on top, gone ones out', async () => {
    const state = new ResourceState<Row[]>();
    await state.load(of(rows({ id: 'a', v: 1 }, { id: 'b', v: 1 }, { id: 'c', v: 1 })));
    await state.patchRows(['b', 'c', 'd'], of(rows({ id: 'b', v: 2 }, { id: 'd', v: 1 })), (r) => r.id);
    expect(state.data()).toEqual(rows({ id: 'd', v: 1 }, { id: 'a', v: 1 }, { id: 'b', v: 2 }));
  });

  it('an optimistic change shows at once and comes back when the server refuses', async () => {
    const state = new ResourceState<Row[]>();
    await state.load(of(rows({ id: 'a', v: 1 }, { id: 'b', v: 1 })));
    const drop = (id: string) => (list: Row[]) => list.filter((r) => r.id !== id);

    await firstValueFrom(state.optimistic(drop('a'), of(true)));
    expect(state.data()).toEqual(rows({ id: 'b', v: 1 }));

    await expect(firstValueFrom(state.optimistic(drop('b'), throwError(() => new Error('in use'))))).rejects.toThrow('in use');
    expect(state.data()).toEqual(rows({ id: 'b', v: 1 }));
  });
});
