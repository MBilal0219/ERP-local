# Ponytail audit, master (2026-12-21)

Audited commit: `2c12c1d` (master). This report only lists problems; it does not change any code.

**What this repo does:** EAS ERP for a brass works company. An Angular front end talks to a .NET 10 API on SQL Server.
Each company (tenant) only sees its own rows; SQL Server row-level security (RLS) enforces this. The app covers
accounts, vouchers, cheques, products, stock, purchases, sales and printing.

**Load assumed:** one small company with several people working at the same time on one server. Two people (or
two browser tabs) can act on the same invoice at the same moment.

## Must fix

1. **The same sale or purchase draft can be posted twice** (`api/src/EAS.PropertyERP.Modules/Sales/SaleService.cs:247-249`, `:483-489`; `Purchasing/PurchaseService.cs:154-156`)
   - **What this is:** Posting turns a draft into a real invoice. It takes a number from the series, takes stock out (or in) and writes a voucher.
   - **Problem:** `DraftForWriteAsync` checks "is it still a draft?" without any lock. Two clicks at the same moment (a double click, two tabs, two users) both pass the check. The second one waits for the series lock, then takes a second number, moves the stock again and writes a second voucher. No unique index stops a second voucher with the same `SourceId`.
   - **Fix:** Before loading the draft, take `AccountsLock.AcquireAsync(db, TenantId, $"sale:{id:N}", ct)` (and `purchase:{id:N}` for purchases). `PostingService.ReverseAsync` already works this way. The second caller then sees the status as Posted and gets "A posted invoice cannot be changed."
   - **If we skip it:** Now and then one invoice is booked twice. Stock and the customer or vendor ledger are wrong, and someone has to find and cancel the copy by hand.

2. **A posted sale or purchase can be cancelled twice** (`Sales/SaleService.cs:354-376`; `Purchasing/PurchaseService.cs:221-240`)
   - **What this is:** Cancel puts the stock back and reverses the vouchers.
   - **Problem:** It has the same gap as posting: it checks `Status == Posted` with no lock. Two cancels at the same moment both put the stock back. The voucher reversal is locked, so the second cancel then fails on the voucher. The stock moves are inside the same transaction, so they roll back, but the user still sees an error. If `JournalEntryId` is null (an invoice of zero value), nothing fails and the stock is put back twice.
   - **Fix:** Use the same lock as in finding 1 (`sale:{id:N}` / `purchase:{id:N}`) at the start of `CancelAsync`, before the status check.
   - **If we skip it:** Rare wrong stock, and confusing "busy" errors when two people cancel at once.

3. **The credit limit can be passed by two invoices at once** (`Sales/SaleService.cs:257-263`)
   - **What this is:** With the rule "Block", an invoice may not take a customer's balance past their credit limit.
   - **Problem:** The balance is read before any lock. Two invoices for the same customer, posted at the same moment, each see the old balance. Both pass, and together they go past the limit.
   - **Fix:** Before reading the balance, take a lock per customer: `AccountsLock.AcquireAsync(db, TenantId, $"party:{customer.Id:N}", ct)`. Do this only when the rule is Block, so other customers are not slowed down.
   - **If we skip it:** The "Block" rule leaks when two people bill the same customer at the same time, which is the very case it should stop.

4. **Stock locks are taken in line order, so two documents can block each other** (`Stock/Ledger/StockLedgerWriter.cs:137`; callers in `Sales/SaleService.cs`, `Purchasing/PurchaseService.cs:231`, `Sales/SaleService.cs:367`, `Stock/Documents/StockDocumentService.cs:162,195`)
   - **What this is:** Each product's stock is locked while it moves, so two people cannot take the same batch at once.
   - **Problem:** Locks are taken one product at a time, in the order the lines were typed. Invoice A has products X then Y; invoice B has Y then X. A holds X and waits for Y, and B holds Y and waits for X. After 15 seconds one of them fails with "Accounts are busy". This is a deadlock: two jobs each wait for the other.
   - **Fix:** Before the line loop, lock all products of the document once, sorted by id: `foreach (var pid in lines.Select(l => l.ProductId).Distinct().Order()) await AccountsLock.AcquireAsync(...)`. The lock inside `StockLedgerWriter` is then taken again by the same transaction, which SQL Server allows, so it costs nothing.
   - **If we skip it:** On busy days, posting sometimes hangs for 15 seconds and then fails, and the user has to try again.

## Should fix

5. **No test covers two people acting on the same document at once** (`api/tests/EAS.PropertyERP.IsolationTests/`)
   - **What this is:** The test project has good tests for tenant isolation, real prints and posting, but posting and cancelling are only tested one call at a time.
   - **Problem:** Findings 1 to 4 can come back later without any test failing.
   - **Fix:** Add one test: create a draft sale and call `PostAsync` twice with `Task.WhenAll` on two separate scopes. Expect one success, one "cannot be changed" error, one voucher and one stock issue. Add the same test for cancel.
   - **If we skip it:** A later refactor can remove the lock and nobody notices.

## Checked and fine

- Tenant isolation: `TenantResolutionMiddleware` checks the token version, session, membership and tenant status. The RLS interceptor sets `SESSION_CONTEXT` on every connection. No raw SQL bypasses it.
- Login and refresh are rate limited (`AuthController`, `RateLimits.AuthStrict`).
- Voucher posting and reversal: reversal is locked and reloaded; a unique index on `ReversalOfId` stops a double reversal.
- Document numbers: `SeriesService.NextAsync` locks each series inside the caller's transaction, and all callers run in a transaction.
- Cheques: each cheque action is locked per cheque.
- Product Excel import: the file size is limited to 5 MB, and field lengths are checked.
- Stock transfer and stock count are created and posted in one step, so they do not have the draft race from finding 1 (they do have the lock order issue from finding 4).

**Verdict:** The base is sound. Fix 1 first (double posting), together with 2, 3 and 4, since they all come down to the same lock pattern, then add test 5.

**Not checked:** the Angular front end in depth; the old Printing canvas code on master (replaced by PR #13); the Property module; background jobs and the notification hub; deploy config. Nothing was run under real parallel load; findings 1 to 4 come from reading the code.
