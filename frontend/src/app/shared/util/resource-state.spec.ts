import { effect, Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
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
});
