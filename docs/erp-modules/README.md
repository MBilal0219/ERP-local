# Brass works ERP: module docs

Read `00-how-eas-accounts-accounting-works.md` first: it explains the accounting in your existing
eas-accounts project and what we keep and fix. The ERP is built on top of the property app
(`D:\Development\eas-properties`), which already has multitenancy, login and roles; the prompt to convert it
is `prompt-convert-property-app-to-erp.md`.

Build order (each module depends on the ones above it):

| # | Module | Depends on |
|---|---|---|
| 01 | Foundation: finish tenancy and login, RealTec theme (light/dark), real-time updates | existing app |
| 01d | Print engine: letterhead, print settings per document, A4/A5/thermal layouts, browser print and PDF | 01, 02 |
| 02 | Company setup and RBAC: modules per company, branches, roles, users tied to branches | 01 |
| 02b | Sidebar designer: drag and drop sidebar per company, role and user; per-user permission grant/deny | 02 |
| 03 | Chart of accounts, parties, ledgers (posting service) | 02 |
| 04 | Cash, banks and cheques | 03 |
| 05 | Units of measure and packing | 02 |
| 06 | Products, variants, BOM | 05 |
| 06b | Barcodes, QR codes and labels: number rules, label designer, printing anywhere, scanning | 06, 07 |
| 07 | Batches, stores, stock ledger | 06 |
| 08 | Purchasing | 03, 04, 07 |
| 09 | Production and costing | 06, 07, 08 |
| 10 | Sales | 03, 04, 05, 07 |
| 11 | Returns | 08, 10 |
| 12 | Scrap sales | 07, 09 |
| 13 | Expenses | 03, 04 |
| 14 | Payroll | 03, 09 |
| 15 | Reports and live dashboard | all |

The first business slice to build after 01-04 is **purchasing and selling** (05-08 and 10), as the
conversion prompt describes. Each of modules 03-15 is a switch the super admin turns on per company
(module 02); 03 is always on when any other business module is on.

Rules that apply to every module:
1. Every document posts through the one posting service (module 03). No module writes ledger rows itself
   or stores a balance.
2. Account ids come from `account_mappings` or account types, never hard-coded.
3. Posted money documents are reversed, not edited or deleted.
4. Stock and money are written in the same database transaction.
5. Every row carries `tenant_id` and `branch_id`; the server checks module, permission and branch on
   every call.
6. After a commit, the change is published on the live hub so open screens update instantly.
7. Colours only through the RealTec semantic tokens; every screen works in light and dark.
