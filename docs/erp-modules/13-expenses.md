# Module 13: Expenses (rent, electricity, gas, repairs, transport)

## Purpose
Record every running cost of the factory and shop so the P&L is complete, with bills that can be paid later.

## Expense heads
Level 5 accounts under EXPENSES in the chart of accounts (module 03): Rent, Electricity, Gas, Machine
repair, Tools, Diesel / generator, Transport, Tea and refreshment, Packing material, Office, Bank charges.
The user adds heads in the chart of accounts; the expense screen only lists postable expense accounts.

## Screens
1. **Expense voucher** (paid now): date, branch, paid from (cash / bank), lines: expense head, amount, note,
   attachment (photo of bill).
2. **Expense bill** (pay later, e.g. electricity bill due on the 20th): supplier party (WAPDA, landlord) or a
   payable head; due date. Payment later through vendor payment (module 08).
3. **Recurring expenses**: rent every month on the 1st creates a draft bill automatically.

## Postings
| Case | Dr | Cr |
|---|---|---|
| Paid now | Expense head | Cash / bank |
| Bill | Expense head | Supplier / landlord account (Payables) or Rent payable |
| Bill paid | Supplier account | Cash / bank |
| Prepaid (e.g. 6 months rent) | Prepaid rent (asset) | Cash; then monthly JV Dr Rent / Cr Prepaid rent |

Optional split: electricity can be split between Factory overhead (feeds production costing) and Shop
expense by a percentage per head.

## Tables
```
expense_vouchers  id, tenant_id, branch_id, voucher_no, date, paid_from_account_id, total, status, journal_entry_id
expense_lines     id, voucher_id, expense_account_id, amount, note, attachment_url, cost_center (FACTORY | SHOP)
recurring_expenses id, tenant_id, expense_account_id, party_id, amount, day_of_month, active
```

## Done when
Paying a Rs 45,000 electricity bill reduces cash by 45,000 and shows under Electricity in the monthly P&L
for the right branch.
