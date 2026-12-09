# Module 04: Cash, banks and cheques

## Idea
Cash boxes, bank accounts and cheques are just accounts (drawers) in the chart of accounts, tagged with a
type so screens find them without hard-coded numbers.

```
Assets → Current assets → Cash and bank → Cash in hand   → Main branch cash, Branch 2 cash, Petty cash
Assets → Current assets → Cash and bank → Banks          → Meezan Bank A/c, HBL A/c ...
Assets → Current assets → Cash and bank → Cheques in hand → (one system account) received, not yet cleared
Liabilities → Current liabilities → Issued cheques        → (one system account) paid, not yet cleared
```
Account types used here: `CASH`, `BANK`, `CHEQUES_IN_HAND`, `ISSUED_CHEQUES`.
Each branch has a default cash account (`branches.default_cash_account_id`).

## Screens
1. **Cash / bank accounts**: create a cash box or bank account (creates the level 5 account under the right
   head with the type set), bank details (branch, account no, IBAN).
2. **Cash receipt / payment**: from or to any party or account; amount; method CASH / BANK / CHEQUE.
3. **Bank transfer / cash deposit**: cash → bank, bank → bank.
4. **Cheque register**: every cheque received or issued with status, filter by due date.
5. **Bank reconciliation** (later): tick cleared lines against the statement.

## Cheques as records
```
cheques  id, tenant_id, branch_id, direction (RECEIVED | ISSUED), party_id, bank_name, cheque_no,
         cheque_date (due date), amount, status (IN_HAND | DEPOSITED | CLEARED | BOUNCED | CANCELLED | ENDORSED),
         deposited_to_account_id, source_type, source_id, journal links
cheque_events  id, cheque_id, status, date, note, journal_entry_id
```

## Owner decisions (2026-12-09)
| Question | Decision |
|---|---|
| Cheque given to a vendor | **Two steps**: on issue Dr Vendor / Cr Issued cheques; the bank is credited only when it clears |
| Received cheque taken to the bank | **Its own step**: In hand → Deposited (to which bank, status only) → Cleared / Bounced |
| Passing a received cheque on to a vendor (endorse) | **Yes**: Dr Vendor / Cr Cheques in hand; the cheque leaves "in hand" and records the vendor |
| Bank charges on a bounced cheque | **Asked every time**: amount, and whether it goes to the party's account or to Bank charges expense |

## Taken from eas-accounts (its cheque lifecycle, `ChequeLifecycleController`, cheque clearance and cheque books)
- **Statuses**: eas-accounts uses Issued → Presented → Cleared / Dishonoured. Here: received In hand → Deposited
  (eas "Presented") → Cleared / Bounced (eas "Dishonoured"), plus Endorsed and Cancelled; issued Issued → Cleared /
  Bounced / Cancelled.
- **Transition check**: a status can only move to its allowed next ones, checked on the server.
- **Timeline**: every cheque shows its history (date, status, note, voucher).
- **Bounce reasons**: a small list the company keeps (insufficient funds, signature differs…), picked when bouncing.
- **Clearing several at once**: tick the cheques on a bank statement date and clear them together (eas "cheque
  clearance"), each still its own voucher.
- **Cheque books** (later step): our own cheque books per bank account, suggesting the next cheque number.
- Not copied: fixed account ids (12 Cheque in hand, 13 PDC) — we find accounts by type and mapping.

## Build parts
| Part | What | State |
|---|---|---|
| 1 | Cash & bank page, bank details, branch default cash | Done 2026-12-09 |
| 2 | Cheque records and register: receive (voucher CQR), issue (voucher CQI), register with due / overdue cards, cheque page with timeline | Done 2026-12-10 |
| 3 | Cheque actions: deposit, clear, bounce (reason + charges asked), endorse, cancel; server transition check; clear several at once | Done 2026-12-10 |
| 4 | Cash book and bank book (`/app/accounts/cash-bank/book`, day by day as eas-accounts' daily cash report), bounced cheques by party (register, Bounced card); cheques due this week = the register's "Due in 7 days" card | Done 2026-12-10 |
| 5 | Voucher print (eas-accounts' day book voucher print: company, voucher facts, lines, totals, Prepared / Checked / Approved; balances per line when Account Control's "Day Book print: party balance" is on) on every voucher, and a cash / bank book print | Done 2026-12-10 |

Cheque vouchers carry `SourceType = CHEQUE` and the cheque id, so they cannot be reversed from the voucher screen:
a mistake is undone through the cheque (cancel, part 3). Cancel reverses the cheque's own voucher.

Part 3 notes: deposit and clear are refused before the cheque's date; a deposited cheque clears into the bank it was
deposited to. Bounce reasons are a fixed list for now (insufficient funds, signature differs, payment stopped,
account closed, words and figures differ, overwriting, stale or post-dated, other); a company-kept list can come
later. A bounced cheque is final; presenting it again means recording a new cheque.

## Postings
| Event | Dr | Cr |
|---|---|---|
| Cash received from customer | Cash | Customer |
| Cheque received from customer | Cheques in hand | Customer |
| Received cheque deposited (optional step) | — status only — | |
| Received cheque cleared | Bank | Cheques in hand |
| Received cheque bounced | Customer | Cheques in hand (and optional bank charges to customer) |
| Received cheque endorsed to a vendor | Vendor | Cheques in hand |
| Cheque issued to vendor | Vendor | Issued cheques |
| Issued cheque cleared | Issued cheques | Bank |
| Issued cheque bounced / cancelled | Issued cheques | Vendor |
| Cash deposited to bank | Bank | Cash |
| Bank charges | Bank charges expense | Bank |

Every event is its own voucher through the posting service (module 03); nothing is edited.

## Reports
Daily cash and bank book for every `CASH` / `BANK` account (not one fixed account), cheques due this week,
bounced cheques by party, bank balance per account.

## Done when
A post-dated cheque received today shows in "Cheques in hand", appears in the due list on its date, and
clearing it moves the amount to the chosen bank in one click.
