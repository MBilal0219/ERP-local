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

export type VoucherType = 'JV' | 'CRV' | 'CPV' | 'BRV' | 'BPV' | 'CTV' | 'OPN';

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
