import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AccountControl, AccountDetails, BouncedByParty, CashBook, Cheque, ChequeAction, ChequeActionBody, ChequeFilter, ChequeRegister, SaveCheque, AccountMaster, CashBankOverview, AccountMasterKind, AuditCheck, ChangeHistoryItem, DashboardBalanceType, MigrationPreview,
  MigrationTarget, SaveAccountControl, SaveAccountMaster, StructureSummary,
  AccountHeadOption, AccountMapping, AccountOption, AccountsDashboard, AccountsSummary, AccountType, BalanceSheet, ChartNode, FiscalYear, Ledger, Party, PartyProfile, PartyType,
  PostVoucher, ProfitAndLoss, TaxSettings, TrialBalance, Voucher, VoucherFilter, VoucherRow,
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
    isControl?: boolean | null; balanceType?: DashboardBalanceType | null; isCoaItem?: boolean; details?: AccountDetails | null;
  }): Observable<ChartNode> {
    return this.http.post<ChartNode>(`${BASE}/chart`, body);
  }

  updateAccount(id: string, body: {
    name: string; nameUr: string | null; description: string | null; isActive: boolean; isFrozen: boolean; type?: AccountType | null;
    isControl?: boolean | null; balanceType?: DashboardBalanceType | null; isCoaItem?: boolean | null; details?: AccountDetails | null;
  }): Observable<ChartNode> {
    return this.http.put<ChartNode>(`${BASE}/chart/${id}`, body);
  }

  moveAccount(id: string, parentId: string): Observable<ChartNode> {
    return this.http.post<ChartNode>(`${BASE}/chart/${id}/move`, { parentId });
  }

  deleteAccount(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/chart/${id}`);
  }

  /** One place up or down among its siblings (Chart of Accounts order). */
  reorderAccount(id: string, up: boolean): Observable<void> {
    return this.http.post<void>(`${BASE}/chart/${id}/reorder`, { up });
  }

  // account control
  control(): Observable<AccountControl> {
    return this.http.get<AccountControl>(`${BASE}/control`);
  }

  saveControl(body: SaveAccountControl): Observable<AccountControl> {
    return this.http.put<AccountControl>(`${BASE}/control`, body);
  }

  structureSummary(): Observable<StructureSummary> {
    return this.http.get<StructureSummary>(`${BASE}/control/summary`);
  }

  hierarchyAudit(): Observable<AuditCheck[]> {
    return this.http.get<AuditCheck[]>(`${BASE}/control/audit/hierarchy`);
  }

  postingAudit(): Observable<AuditCheck[]> {
    return this.http.get<AuditCheck[]>(`${BASE}/control/audit/postings`);
  }

  structureHistory(): Observable<ChangeHistoryItem[]> {
    return this.http.get<ChangeHistoryItem[]>(`${BASE}/control/history`);
  }

  previewMigration(target: MigrationTarget): Observable<MigrationPreview> {
    return this.http.post<MigrationPreview>(`${BASE}/control/migration/preview`, target);
  }

  applyMigration(target: MigrationTarget, token: string): Observable<MigrationPreview> {
    return this.http.post<MigrationPreview>(`${BASE}/control/migration/apply`, { target, token });
  }

  // account types, countries, currencies
  masters(kind: AccountMasterKind): Observable<AccountMaster[]> {
    return this.http.get<AccountMaster[]>(`${BASE}/masters/${kind}`);
  }

  createMaster(kind: AccountMasterKind, body: SaveAccountMaster): Observable<AccountMaster> {
    return this.http.post<AccountMaster>(`${BASE}/masters/${kind}`, body);
  }

  updateMaster(kind: AccountMasterKind, id: string, body: SaveAccountMaster): Observable<AccountMaster> {
    return this.http.put<AccountMaster>(`${BASE}/masters/${kind}/${id}`, body);
  }

  deleteMaster(kind: AccountMasterKind, id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/masters/${kind}/${id}`);
  }

  // cash & bank (module 04)
  cashBank(): Observable<CashBankOverview> {
    return this.http.get<CashBankOverview>(`${BASE}/cash-bank`);
  }

  setDefaultCash(branchId: string, accountId: string | null): Observable<CashBankOverview> {
    return this.http.put<CashBankOverview>(`${BASE}/cash-bank/branches/${branchId}/default-cash`, { accountId });
  }

  cashBook(kind: 'Cash' | 'Bank', accountId: string | null, from: string, to: string): Observable<CashBook> {
    const params: Record<string, string> = { kind, from, to };
    if (accountId) params['accountId'] = accountId;
    return this.http.get<CashBook>(`${BASE}/cash-bank/book`, { params });
  }

  bouncedByParty(): Observable<BouncedByParty[]> {
    return this.http.get<BouncedByParty[]>(`${BASE}/cheques/bounced-by-party`);
  }

  cheques(filter: ChequeFilter): Observable<ChequeRegister> {
    let params = new HttpParams().set('page', filter.page).set('pageSize', filter.pageSize);
    for (const key of ['direction', 'status', 'dueFrom', 'dueTo', 'search'] as const) {
      const value = filter[key];
      if (value) params = params.set(key, value);
    }
    if (filter.pending) params = params.set('pending', true);
    return this.http.get<ChequeRegister>(`${BASE}/cheques`, { params });
  }

  cheque(id: string): Observable<Cheque> {
    return this.http.get<Cheque>(`${BASE}/cheques/${id}`);
  }

  chequeAction(id: string, action: ChequeAction, body: ChequeActionBody): Observable<Cheque> {
    return this.http.post<Cheque>(`${BASE}/cheques/${id}/${action.toLowerCase()}`, body);
  }

  clearCheques(ids: string[], date: string, bankAccountId: string | null): Observable<{ cleared: number }> {
    return this.http.post<{ cleared: number }>(`${BASE}/cheques/clear`, { ids, date, bankAccountId });
  }

  saveCheque(direction: 'received' | 'issued', body: SaveCheque): Observable<Cheque> {
    return this.http.post<Cheque>(`${BASE}/cheques/${direction}`, body);
  }

  // mappings
  mappings(): Observable<AccountMapping[]> {
    return this.http.get<AccountMapping[]>(`${BASE}/mappings`);
  }

  setMapping(key: string, accountId: string): Observable<AccountMapping[]> {
    return this.http.put<AccountMapping[]>(`${BASE}/mappings/${key}`, { accountId });
  }

  // sales tax
  tax(): Observable<TaxSettings> {
    return this.http.get<TaxSettings>(`${BASE}/tax`);
  }

  setTaxEnabled(enabled: boolean): Observable<TaxSettings> {
    return this.http.put<TaxSettings>(`${BASE}/tax`, { enabled });
  }

  addTaxRate(body: { percent: number; effectiveFrom: string; notes: string | null }): Observable<TaxSettings> {
    return this.http.post<TaxSettings>(`${BASE}/tax/rates`, body);
  }

  deleteTaxRate(id: string): Observable<TaxSettings> {
    return this.http.delete<TaxSettings>(`${BASE}/tax/rates/${id}`);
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

  createParty(body: { type: PartyType; roles: PartyType[]; profile: PartyProfile; openingBalance: number; openingDate: string | null; headId: string | null; details?: AccountDetails | null }): Observable<Party> {
    return this.http.post<Party>(`${BASE}/parties`, body);
  }

  updateParty(id: string, body: { roles: PartyType[]; profile: PartyProfile; isActive: boolean; headId: string | null; details?: AccountDetails | null }): Observable<Party> {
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

  /** Default period: this month so far. */
  dashboard(period?: { from: string; to: string }): Observable<AccountsDashboard> {
    return this.http.get<AccountsDashboard>(`${BASE}/reports/dashboard`, { params: period ? { from: period.from, to: period.to } : {} });
  }
}
