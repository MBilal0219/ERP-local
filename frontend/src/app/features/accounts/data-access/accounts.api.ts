import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AccountHeadOption, AccountMapping, AccountOption, AccountsSummary, AccountType, BalanceSheet, ChartNode, FiscalYear, Ledger, Party, PartyProfile, PartyType,
  PostVoucher, ProfitAndLoss, TrialBalance, Voucher, VoucherFilter, VoucherRow,
} from './accounts.models';

interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

const BASE = '/api/accounts';

/** HTTP client of the accounts module. The API enforces module, permission and branch on every call. */
@Injectable({ providedIn: 'root' })
export class AccountsApi {
  private readonly http = inject(HttpClient);

  // chart of accounts
  chart(): Observable<ChartNode[]> {
    return this.http.get<ChartNode[]>(`${BASE}/chart`);
  }

  options(types: AccountType[] = []): Observable<AccountOption[]> {
    let params = new HttpParams();
    for (const t of types) params = params.append('types', t);
    return this.http.get<AccountOption[]>(`${BASE}/chart/options`, { params });
  }

  createAccount(body: {
    parentId: string; name: string; nameUr: string | null; description: string | null; isPostable: boolean; type?: AccountType | null;
    openingBalance?: number; openingDate?: string | null; branchId?: string | null;
  }): Observable<ChartNode> {
    return this.http.post<ChartNode>(`${BASE}/chart`, body);
  }

  updateAccount(id: string, body: { name: string; nameUr: string | null; description: string | null; isActive: boolean; isFrozen: boolean; type?: AccountType | null }): Observable<ChartNode> {
    return this.http.put<ChartNode>(`${BASE}/chart/${id}`, body);
  }

  moveAccount(id: string, parentId: string): Observable<ChartNode> {
    return this.http.post<ChartNode>(`${BASE}/chart/${id}/move`, { parentId });
  }

  deleteAccount(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/chart/${id}`);
  }

  // mappings
  mappings(): Observable<AccountMapping[]> {
    return this.http.get<AccountMapping[]>(`${BASE}/mappings`);
  }

  setMapping(key: string, accountId: string): Observable<AccountMapping[]> {
    return this.http.put<AccountMapping[]>(`${BASE}/mappings/${key}`, { accountId });
  }

  // financial years
  fiscalYears(): Observable<FiscalYear[]> {
    return this.http.get<FiscalYear[]>(`${BASE}/fiscal-years`);
  }

  addFiscalYear(previous: boolean): Observable<FiscalYear[]> {
    return this.http.post<FiscalYear[]>(`${BASE}/fiscal-years`, { previous });
  }

  setYearClosed(id: string, closed: boolean): Observable<FiscalYear[]> {
    return this.http.put<FiscalYear[]>(`${BASE}/fiscal-years/${id}/closed`, { closed });
  }

  setPeriodLocked(id: string, locked: boolean): Observable<FiscalYear[]> {
    return this.http.put<FiscalYear[]>(`${BASE}/fiscal-years/periods/${id}/locked`, { locked });
  }

  // parties
  parties(role?: PartyType): Observable<Party[]> {
    return this.http.get<Party[]>(`${BASE}/parties`, { params: role ? { role } : {} });
  }

  /** Heads a party of this type can be filed under; the default (Account mappings) first. */
  partyHeads(type: PartyType): Observable<AccountHeadOption[]> {
    return this.http.get<AccountHeadOption[]>(`${BASE}/parties/heads`, { params: { type } });
  }

  party(id: string): Observable<Party> {
    return this.http.get<Party>(`${BASE}/parties/${id}`);
  }

  createParty(body: { type: PartyType; roles: PartyType[]; profile: PartyProfile; openingBalance: number; openingDate: string | null; headId: string | null }): Observable<Party> {
    return this.http.post<Party>(`${BASE}/parties`, body);
  }

  updateParty(id: string, body: { roles: PartyType[]; profile: PartyProfile; isActive: boolean; headId: string | null }): Observable<Party> {
    return this.http.put<Party>(`${BASE}/parties/${id}`, body);
  }

  deleteParty(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/parties/${id}`);
  }

  // vouchers
  vouchers(filter: VoucherFilter): Observable<Paged<VoucherRow>> {
    let params = new HttpParams().set('page', filter.page).set('pageSize', filter.pageSize);
    for (const key of ['type', 'from', 'to', 'search'] as const) {
      const value = filter[key];
      if (value) params = params.set(key, value);
    }
    return this.http.get<Paged<VoucherRow>>(`${BASE}/vouchers`, { params });
  }

  voucher(id: string): Observable<Voucher> {
    return this.http.get<Voucher>(`${BASE}/vouchers/${id}`);
  }

  postVoucher(body: PostVoucher): Observable<Voucher> {
    return this.http.post<Voucher>(`${BASE}/vouchers`, body);
  }

  reverseVoucher(id: string, date: string, reason: string): Observable<Voucher> {
    return this.http.post<Voucher>(`${BASE}/vouchers/${id}/reverse`, { date, reason });
  }

  // ledgers and statements
  ledger(accountId: string, from: string, to: string): Observable<Ledger> {
    return this.http.get<Ledger>(`${BASE}/ledger/${accountId}`, { params: { from, to } });
  }

  trialBalance(from: string, to: string, includeZero = false): Observable<TrialBalance> {
    return this.http.get<TrialBalance>(`${BASE}/reports/trial-balance`, { params: { from, to, includeZero } });
  }

  profitAndLoss(from: string, to: string): Observable<ProfitAndLoss> {
    return this.http.get<ProfitAndLoss>(`${BASE}/reports/profit-and-loss`, { params: { from, to } });
  }

  balanceSheet(asOf: string): Observable<BalanceSheet> {
    return this.http.get<BalanceSheet>(`${BASE}/reports/balance-sheet`, { params: { asOf } });
  }

  summary(): Observable<AccountsSummary> {
    return this.http.get<AccountsSummary>(`${BASE}/reports/summary`);
  }
}
