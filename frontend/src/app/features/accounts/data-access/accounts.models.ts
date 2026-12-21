/** Contracts of /api/accounts/* (ERP module 03). Balances are signed: debit positive. */

export type AccountNature = 'Asset' | 'Liability' | 'Equity' | 'Income' | 'Expense';

export type AccountType =
  | 'General' | 'Cash' | 'Bank' | 'ChequesInHand' | 'IssuedCheques' | 'Customer' | 'Vendor' | 'ScrapBuyer' | 'Contractor' | 'OtherParty'
  | 'EmployeePayable' | 'EmployeeAdvance' | 'Inventory' | 'FixedAsset' | 'Tax' | 'Loan' | 'Income' | 'CostOfSales' | 'Expense' | 'Equity';

export interface ChartNode {
  id: string;
  parentId: string | null;
  level: number;
  code: string;
  name: string;
  nameUr: string | null;
  description: string | null;
  nature: AccountNature;
  type: AccountType;
  isPostable: boolean;
  isSystem: boolean;
  isActive: boolean;
  isFrozen: boolean;
  partyId: string | null;
  balance: number;
  /** Account Control level: Category › Control › MainGroup › Group › Account. */
  role: AccountRole;
  isControl: boolean;
  balanceType: DashboardBalanceType;
  /** Groups: false keeps it out of the printed chart of accounts. */
  isCoaItem: boolean;
  /** Accounts only: the sub account form options. */
  details: AccountDetails | null;
}

export type AccountRole = 'Category' | 'Control' | 'MainGroup' | 'Group' | 'Account';
export type DashboardBalanceType = 'None' | 'Receivable' | 'Payable';

export interface AccountDetails {
  classId: string | null;
  countryId: string | null;
  currencyId: string | null;
  contactPerson: string | null;
  phone: string | null;
  ntn: string | null;
  strn: string | null;
  address: string | null;
  creditLimit: number | null;
  salePercent: number | null;
  /** First = the default sale person. */
  salePersonIds: string[];
  /** Bank accounts only (module 04). The bank's name is the account's own name. */
  bankBranch?: string | null;
  bankAccountNo?: string | null;
  iban?: string | null;
}

/** Module 04 (GET /cash-bank): cash boxes and bank accounts with balances, the heads they go under, branch defaults. */
export interface CashBankAccount {
  id: string;
  code: string;
  name: string;
  type: 'Cash' | 'Bank';
  headId: string;
  headName: string;
  /** Debit positive, for the branches the user sees. */
  balance: number;
  isActive: boolean;
  isFrozen: boolean;
  bankBranch: string | null;
  bankAccountNo: string | null;
  iban: string | null;
  /** Branches whose cash vouchers start with this account. */
  defaultFor: string[];
}

export interface CashBankHead {
  id: string;
  code: string;
  name: string;
  type: 'Cash' | 'Bank';
}

export interface BranchCash {
  branchId: string;
  name: string;
  isHeadOffice: boolean;
  defaultCashAccountId: string | null;
}

export interface CashBankOverview {
  accounts: CashBankAccount[];
  heads: CashBankHead[];
  branches: BranchCash[];
}

/** Account Control settings (GET/PUT /control). hasSaved false = defaults shown, nothing saved yet. */
export interface AccountControl {
  hasSaved: boolean;
  isActive: boolean;
  useMainGroup: boolean;
  useGroup: boolean;
  maxGroupDepth: number;
  requireAllEnabledLevels: boolean;
  allowDirectAccountUnderControl: boolean;
  useAccountClass: boolean;
  showExtraDetails: boolean;
  useCountry: boolean;
  useCurrency: boolean;
  salePersonLabel: string;
  multiSalePerson: boolean;
  salePersonControlIds: string[];
  dayBookPrintBalance: boolean;
  updatedAt: string | null;
  updatedBy: string | null;
}

export type SaveAccountControl = Omit<AccountControl, 'hasSaved' | 'updatedAt' | 'updatedBy'>;

export interface LevelMetric {
  role: AccountRole;
  label: string;
  count: number;
  enabled: boolean;
}

export interface StructureSummary {
  levels: LevelMetric[];
  hierarchyIssues: number;
  postingIssues: number;
  postingAccounts: number;
  totalBalance: number;
  receivable: number;
  payable: number;
}

export interface AuditRow {
  id: string;
  code: string;
  name: string;
  path: string;
  role: AccountRole;
  message: string;
}

export interface AuditCheck {
  kind: string;
  title: string;
  description: string;
  rows: AuditRow[];
}

export interface ChangeHistoryItem {
  id: string;
  at: string;
  action: string;
  entityId: string | null;
  user: string | null;
  changesJson: string | null;
}

export type MigrationMode = 'Levels' | 'Recode';

export interface MigrationTarget {
  mode: MigrationMode;
  useMainGroup: boolean;
  useGroup: boolean;
  maxGroupDepth: number;
}

export interface MigrationRow {
  id: string;
  name: string;
  isPostable: boolean;
  oldCode: string;
  newCode: string;
  oldParent: string;
  newParent: string;
  /** Why the row cannot be applied; null = fine. */
  blocked: string | null;
}

export interface MigrationPreview {
  target: MigrationTarget;
  token: string;
  generatedAt: string;
  expiresAt: string;
  rows: MigrationRow[];
  removedGroups: MigrationRow[];
  affected: number;
  blocked: number;
}

export type AccountMasterKind = 'Classes' | 'Countries' | 'Currencies';

/** An account type (class), country or currency. */
export interface AccountMaster {
  id: string;
  name: string;
  nameUr: string | null;
  code: string | null;
  ratePkr: number | null;
  isActive: boolean;
  accounts: number;
}

export interface SaveAccountMaster {
  name: string;
  nameUr?: string | null;
  code?: string | null;
  ratePkr?: number | null;
  isActive: boolean;
}

export interface AccountOption {
  id: string;
  code: string;
  name: string;
  type: AccountType;
  nature: AccountNature;
  path: string;
  partyId: string | null;
}

/** A head a party's account can go under (GET /parties/heads). */
export interface AccountHeadOption {
  id: string;
  code: string;
  name: string;
  path: string;
  isDefault: boolean;
}

/** Kinds a group of each category may have; the rest inherit from the group above. Mirrors AccountHeadTypes (API). */
export const HEAD_TYPES: Record<AccountNature, AccountType[]> = {
  Asset: ['General', 'Cash', 'Bank', 'ChequesInHand', 'Customer', 'ScrapBuyer', 'OtherParty', 'EmployeeAdvance', 'Inventory', 'FixedAsset', 'Tax'],
  Liability: ['General', 'IssuedCheques', 'Vendor', 'Contractor', 'EmployeePayable', 'Tax', 'Loan'],
  Equity: ['General', 'Equity'],
  Income: ['General', 'Income'],
  Expense: ['General', 'CostOfSales', 'Expense'],
};

export interface AccountMapping {
  key: string;
  label: string;
  group: string;
  isHead: boolean;
  accountId: string | null;
  accountCode: string | null;
  accountName: string | null;
}

export interface FiscalPeriod {
  id: string;
  startDate: string;
  endDate: string;
  status: 'Open' | 'Locked';
}

export interface FiscalYear {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  status: 'Open' | 'Closed';
  vouchers: number;
  periods: FiscalPeriod[];
}

export type VoucherType = 'JV' | 'CRV' | 'CPV' | 'BRV' | 'BPV' | 'CTV' | 'OPN' | 'CQR' | 'CQI';

export interface VoucherRow {
  id: string;
  voucherNo: string;
  voucherType: string;
  date: string;
  narration: string | null;
  reference: string | null;
  amount: number;
  status: 'Posted' | 'Reversed';
  isReversal: boolean;
  branchId: string;
  branchName: string;
  createdBy: string | null;
  createdAt: string;
}

export interface VoucherLine {
  lineNo: number;
  accountId: string;
  accountCode: string;
  accountName: string;
  debit: number;
  credit: number;
  narration: string | null;
}

export interface Voucher extends Omit<VoucherRow, 'isReversal'> {
  sourceType: string | null;
  reversalOf: { id: string; voucherNo: string } | null;
  reversedBy: { id: string; voucherNo: string } | null;
  reversalReason: string | null;
  canReverse: boolean;
  lines: VoucherLine[];
}

export interface VoucherFilter {
  type?: string;
  from?: string;
  to?: string;
  search?: string;
  page: number;
  pageSize: number;
}

export interface PostLine {
  accountId: string;
  debit: number;
  credit: number;
  narration: string | null;
}

export interface PostVoucher {
  voucherType: VoucherType;
  branchId: string | null;
  date: string;
  narration: string | null;
  reference: string | null;
  lines: PostLine[];
}

export type PartyType = 'Customer' | 'Vendor' | 'ScrapBuyer' | 'Contractor' | 'Employee' | 'Other';

export interface PartyProfile {
  name: string;
  nameUr: string | null;
  contactPerson: string | null;
  phone: string | null;
  whatsApp: string | null;
  email: string | null;
  cnic: string | null;
  ntn: string | null;
  strn: string | null;
  address: string | null;
  city: string | null;
  creditLimit: number | null;
  creditDays: number | null;
  notes: string | null;
  branchId: string | null;
}

export interface Party extends PartyProfile {
  id: string;
  code: string;
  type: PartyType;
  roles: PartyType[];
  ledgerAccountId: string;
  ledgerAccountCode: string;
  headId: string;
  headName: string;
  advanceAccountId: string | null;
  isActive: boolean;
  balance: number;
}

export interface LedgerRow {
  entryId: string;
  date: string;
  voucherNo: string;
  voucherType: string;
  reference: string | null;
  narration: string | null;
  against: string;
  accountName: string;
  debit: number;
  credit: number;
  balance: number;
  isReversed: boolean;
}

export interface Ledger {
  accountId: string;
  code: string;
  name: string;
  nature: AccountNature;
  isGroup: boolean;
  path: string;
  partyId: string | null;
  from: string;
  to: string;
  opening: number;
  debit: number;
  credit: number;
  closing: number;
  rows: LedgerRow[];
  isTruncated: boolean;
}

export interface TrialBalanceRow {
  id: string;
  level: number;
  code: string;
  name: string;
  isPostable: boolean;
  opening: number;
  debit: number;
  credit: number;
  closing: number;
}

export interface TrialBalance {
  from: string;
  to: string;
  rows: TrialBalanceRow[];
  openingDebit: number;
  openingCredit: number;
  debit: number;
  credit: number;
  closingDebit: number;
  closingCredit: number;
  isBalanced: boolean;
}

export interface StatementRow {
  id: string;
  level: number;
  code: string;
  name: string;
  isPostable: boolean;
  amount: number;
}

export interface ProfitAndLoss {
  from: string;
  to: string;
  income: StatementRow[];
  costOfSales: StatementRow[];
  expenses: StatementRow[];
  totalIncome: number;
  totalCostOfSales: number;
  grossProfit: number;
  totalExpenses: number;
  netProfit: number;
}

export interface BalanceSheet {
  asOf: string;
  assets: StatementRow[];
  liabilities: StatementRow[];
  equity: StatementRow[];
  retainedEarnings: number;
  currentProfit: number;
  totalAssets: number;
  totalLiabilities: number;
  totalEquity: number;
  isBalanced: boolean;
}

export interface AccountsSummary {
  cash: number;
  bank: number;
  chequesInHand: number;
  receivable: number;
  payable: number;
  monthStart: string;
  monthIncome: number;
  monthExpense: number;
  monthProfit: number;
  todayVouchers: number;
}

/** Income and costs (cost of sales + expenses) of one calendar month; `month` is its first day. */
export interface DashboardMonth {
  month: string;
  income: number;
  expense: number;
}

/** Balance is positive: what the party owes you (receivables) or what you owe it (payables). */
export interface DashboardParty {
  id: string;
  code: string;
  name: string;
  type: PartyType;
  balance: number;
  creditLimit: number | null;
}

/** GET /api/accounts/reports/dashboard — the summary plus last month to the same day, six months and top parties. */
export interface AccountsDashboard {
  /** Balances are as of this day; income and costs are from summary.monthStart to it. */
  summary: AccountsSummary;
  periodTo: string;
  previousFrom: string;
  previousTo: string;
  previousIncome: number;
  previousExpense: number;
  months: DashboardMonth[];
  receivableParties: number;
  payableParties: number;
  overCreditLimit: number;
  topReceivables: DashboardParty[];
  topPayables: DashboardParty[];
  /** Each branch the caller sees: income and costs in the period. */
  branches: DashboardBranch[];
}

export interface DashboardBranch {
  id: string;
  name: string;
  income: number;
  expense: number;
}

// cheques (module 04)
export type ChequeDirection = 'Received' | 'Issued';
export type ChequeStatus = 'InHand' | 'Deposited' | 'Cleared' | 'Bounced' | 'Endorsed' | 'Cancelled' | 'Issued';
export type ChequeAction = 'Deposit' | 'Clear' | 'Bounce' | 'Endorse' | 'Cancel';
export type BounceChargesTo = 'Party' | 'Expense';

/** Body of POST /cheques/:id/{deposit|clear|bounce|endorse|cancel}; each action reads the fields it needs. */
export interface ChequeActionBody {
  date: string;
  bankAccountId?: string | null;
  toAccountId?: string | null;
  reason?: string | null;
  charges?: number | null;
  chargesTo?: BounceChargesTo | null;
}

export interface ChequeRow {
  id: string;
  direction: ChequeDirection;
  status: ChequeStatus;
  chequeNo: string;
  bankName: string;
  chequeDate: string;
  entryDate: string;
  amount: number;
  accountId: string;
  accountCode: string;
  accountName: string;
  bankAccountId: string | null;
  bankAccountName: string | null;
  branchId: string;
  branchName: string;
  journalEntryId: string;
  voucherNo: string;
}

/** Totals over the visible branches, whatever the filter. "Due" = cheque date within the next 7 days. */
export interface ChequeSummary {
  inHandCount: number;
  inHandAmount: number;
  dueCount: number;
  dueAmount: number;
  overdueCount: number;
  overdueAmount: number;
  issuedCount: number;
  issuedAmount: number;
  bouncedCount: number;
  bouncedAmount: number;
}

export interface ChequeRegister {
  page: { items: ChequeRow[]; total: number; page: number; pageSize: number };
  summary: ChequeSummary;
}

export interface ChequeFilter {
  direction: ChequeDirection | '';
  status: ChequeStatus | '';
  pending: boolean;
  dueFrom: string;
  dueTo: string;
  search: string;
  page: number;
  pageSize: number;
}

export interface ChequeEvent {
  id: string;
  status: ChequeStatus;
  date: string;
  note: string | null;
  journalEntryId: string | null;
  voucherNo: string | null;
  createdBy: string | null;
  createdAt: string;
}

export interface Cheque {
  id: string;
  direction: ChequeDirection;
  status: ChequeStatus;
  chequeNo: string;
  bankName: string;
  chequeDate: string;
  entryDate: string;
  amount: number;
  accountId: string;
  accountCode: string;
  accountName: string;
  partyId: string | null;
  bankAccountId: string | null;
  bankAccountName: string | null;
  endorsedToAccountId: string | null;
  endorsedToName: string | null;
  branchId: string;
  branchName: string;
  narration: string | null;
  reference: string | null;
  journalEntryId: string;
  voucherNo: string;
  createdBy: string | null;
  createdAt: string;
  events: ChequeEvent[];
  /** What can be done next (server decides). */
  actions: ChequeAction[];
}

/** POST /cheques/received (bankName = drawer's bank) or /cheques/issued (bankAccountId = our bank). */
export interface SaveCheque {
  branchId: string | null;
  accountId: string;
  chequeNo: string;
  bankName?: string;
  bankAccountId?: string;
  chequeDate: string;
  entryDate: string;
  amount: number;
  narration: string | null;
  reference: string | null;
}

// cash & bank book (module 04)
export interface BookLine {
  entryId: string;
  voucherNo: string;
  voucherType: string;
  accountId: string;
  accountName: string;
  against: string;
  narration: string | null;
  reference: string | null;
  receipt: number;
  payment: number;
  balance: number;
  isReversed: boolean;
}

export interface BookDay {
  date: string;
  opening: number;
  receipts: number;
  payments: number;
  closing: number;
  lines: BookLine[];
}

/** GET /cash-bank/book — cash or bank book, day by day. */
export interface CashBook {
  kind: 'Cash' | 'Bank';
  accountId: string | null;
  from: string;
  to: string;
  accounts: { id: string; code: string; name: string }[];
  opening: number;
  receipts: number;
  payments: number;
  closing: number;
  days: BookDay[];
  isTruncated: boolean;
}

export interface BouncedByParty {
  accountId: string;
  accountCode: string;
  accountName: string;
  direction: ChequeDirection;
  count: number;
  amount: number;
  lastBounced: string;
}

export interface TaxRate {
  id: string;
  percent: number;
  effectiveFrom: string;
  notes: string | null;
  createdAt: string;
}

/** Sales tax switch and its dated rates, newest first; currentPercent is the rate on today (null when none starts yet). */
export interface TaxSettings {
  enabled: boolean;
  currentPercent: number | null;
  rates: TaxRate[];
}
