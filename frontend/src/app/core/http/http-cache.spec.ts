import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { vi } from 'vitest';
import { ResourceState } from '../../shared/util/resource-state';
import { AuthStore } from '../auth/data-access/auth.store';
import { BranchStore } from '../company/branch.store';
import { httpCacheInterceptor } from './http-cache';

describe('API read cache (stale while revalidate)', () => {
  let http: HttpClient;
  let server: HttpTestingController;
  const me = signal<unknown>({ user: { id: 'u1' }, session: { tenant: { id: 't1' } } });
  const branch = signal<{ id: string } | null>({ id: 'b1' });

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([httpCacheInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthStore, useValue: { me } },
        { provide: BranchStore, useValue: { selected: branch } },
      ],
    });
    http = TestBed.inject(HttpClient);
    server = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    server.verify();
    vi.restoreAllMocks();
  });

  /** Past the 5 s in which an answer is used without asking again. */
  const later = () => {
    const now = Date.now() + 6_000;
    vi.spyOn(Date, 'now').mockReturnValue(now);
  };

  it('a page opened again shows the last rows at once, then the server answer when it differs', async () => {
    const first = new ResourceState<number[]>();
    const done = first.load(http.get<number[]>('/api/sales/invoices'));
    server.expectOne('/api/sales/invoices').flush([1, 2]);
    await done;
    later();

    const again = new ResourceState<number[]>();
    const loading = again.load(http.get<number[]>('/api/sales/invoices'));
    expect(again.data()).toEqual([1, 2]);   // before the server answers: no skeleton
    expect(again.loading()).toBe(false);
    server.expectOne('/api/sales/invoices').flush([1, 2, 3]);
    await loading;
    expect(again.data()).toEqual([1, 2, 3]);
  });

  it('a record deleted meanwhile shows its error, not the cached copy, and is not cached again', async () => {
    const first = new ResourceState<{ id: number }>();
    const done = first.load(http.get<{ id: number }>('/api/sales/invoices/7'));
    server.expectOne('/api/sales/invoices/7').flush({ id: 7 });
    await done;
    later();

    const again = new ResourceState<{ id: number }>();
    const loading = again.load(http.get<{ id: number }>('/api/sales/invoices/7'));
    expect(again.data()).toEqual({ id: 7 });
    server.expectOne('/api/sales/invoices/7').flush({ title: 'Not found' }, { status: 404, statusText: 'Not Found' });
    await loading;
    expect(again.data()).toBeNull();
    expect(again.error()).toBeTruthy();

    const third = new ResourceState<{ id: number }>();
    void third.load(http.get<{ id: number }>('/api/sales/invoices/7'));
    expect(third.data()).toBeNull();
    server.expectOne('/api/sales/invoices/7').flush({}, { status: 404, statusText: 'Not Found' });
  });

  it('an answer under 5 s old (a hover prefetch, then the click) is used without asking again', async () => {
    const warm = firstValueFrom(http.get('/api/sales/invoices/3'));
    server.expectOne('/api/sales/invoices/3').flush({ id: 3 });
    await warm;
    const page = new ResourceState<{ id: number }>();
    await page.load(http.get<{ id: number }>('/api/sales/invoices/3'));
    expect(page.data()).toEqual({ id: 3 });
    server.expectNone('/api/sales/invoices/3');
  });

  it('other callers get one fresh answer; two reads of one URL at once make one request', async () => {
    const warm = firstValueFrom(http.get('/api/stock/stores'));
    server.expectOne('/api/stock/stores').flush(['old']);
    await warm;

    const a = firstValueFrom(http.get('/api/stock/stores'));
    const b = firstValueFrom(http.get('/api/stock/stores'));
    server.expectOne('/api/stock/stores').flush(['new']);
    expect(await a).toEqual(['new']);
    expect(await b).toEqual(['new']);
  });

  it('a save in a module forgets that module; another branch or company never sees the rows', async () => {
    const warm = firstValueFrom(http.get('/api/sales/invoices'));
    server.expectOne('/api/sales/invoices').flush([1]);
    await warm;

    branch.set({ id: 'b2' });
    const other = new ResourceState<number[]>();
    void other.load(http.get<number[]>('/api/sales/invoices'));
    expect(other.data()).toBeNull();
    server.expectOne('/api/sales/invoices').flush([9]);
    branch.set({ id: 'b1' });

    const save = firstValueFrom(http.post('/api/sales/invoices', {}));
    server.expectOne({ method: 'POST', url: '/api/sales/invoices' }).flush({});
    await save;
    const after = new ResourceState<number[]>();
    void after.load(http.get<number[]>('/api/sales/invoices'));
    expect(after.data()).toBeNull();
    server.expectOne('/api/sales/invoices').flush([1, 2]);
  });
});
