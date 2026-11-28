# M04 — Plazas & Units (shops)

> **SUPERSEDED 2026-10-01** by [04-property-setup.md](04-property-setup.md) and [04b-rate-cards.md](04b-rate-cards.md).
> The code described here is the demo placeholder; Stage 2 rebuilds it (typed floor, fixed type list, rent, sale price and
> occupant on the unit are removed). Kept for history only.

**Status:** ~~🟨 First cut built 2026-10-01 for the owner demo~~ — superseded.

## 1. Purpose
A tenant records its plazas (buildings) and the shops / offices / apartments inside them, with status and rent.

## 2. Data model (tenant-owned, RLS script `003_property_tables.sql`)
- `Plazas`: Name (unique per tenant among live rows), Code, Address, City, Floors, Notes, CreatedAt/By, DeletedAt.
- `Units`: PlazaId (composite FK `(TenantId, PlazaId)`), UnitNo (unique per plaza among live rows), Floor, Type
  (Shop/Office/Apartment/Other), Status (Available/Rented/Sold/Reserved), AreaSqFt, MonthlyRent, SalePrice,
  OccupantName (free text until the Parties module), Notes, DeletedAt.
- Deletes are soft. A plaza with live units cannot be deleted (409 `plaza_in_use`).
- `Tenant.MaxPlazas` / `MaxUnits` are enforced on create.

## 3. Permissions
`Plazas.View`, `Plazas.Manage` (Admin gets both, Viewer gets View — added by the catalog sync).

## 4. API
| Method | Route | Permission |
|---|---|---|
| GET | `/api/plazas` · `/api/plazas/summary` · `/api/plazas/{id}` · `/api/plazas/{id}/units` · `/api/units/{id}` | Plazas.View |
| POST | `/api/plazas` · `/api/plazas/{id}/units` | Plazas.Manage |
| PUT | `/api/plazas/{id}` · `/api/units/{id}` | Plazas.Manage |
| DELETE | `/api/plazas/{id}` · `/api/units/{id}` | Plazas.Manage |

Audit: `plaza.created|updated|deleted`, `unit.created|updated|deleted`.

## 5. Screens (`features/plazas`)
`/app/plazas` list + totals · `/app/plazas/new` · `/app/plazas/:id` (numbers + shops grid) · `/app/plazas/:id/edit` ·
`/app/plazas/:id/shops/new` · `/app/plazas/:id/shops/:unitId`. Dashboard shows plazas, shops, available, monthly rent.

## 5.1 Owner requirements for the real version (2026-10-01) — NOT built yet
The first cut is a demo placeholder. The owner requires:
1. **Master data first.** Floors, portions/blocks and unit categories are master lists with their own screens; the shop form picks them from dropdowns (no free text, no fixed lists).
2. **Rate cards.** A rent rate and a sale rate per square foot are kept per category (optionally per plaza / floor). Entering a unit's area calculates the standard amount = area × rate.
3. **Rent.** The rent is auto-filled with the standard amount; the user may raise it. Standard and agreed amounts are both stored (profit analysis).
4. **Rate history.** A rate change is a new dated version; earlier versions are never overwritten. Each agreement / sale stores the rate it used.
5. **Sale.** A unit can be sold instead of rented: store the estimated price (area × sale rate at that time) and the final agreed price.
6. **Ledger-ready.** Rent and sale go through obligations → receipts → allocations and the PostingService (see .cursorrules money rules); no amounts typed directly on the unit.

Open points to confirm: may the agreed amount be lower than the standard? Does a rate change re-price existing agreements or only new ones?

## 6. Open / not done
- [ ] Backend tests for M04 (isolation T-cases for Plazas/Units, limits, delete rules) — only browser-checked so far.
- [ ] `UserPlazaAccess` FK to Plazas and per-plaza access scoping.
- [ ] Platform tenant counts (plazas / units) still show "—".
- [ ] Renter / owner as real parties, rent agreements, receipts (Phase 2 money rules).
- [ ] Server-side paging for large unit lists.

## 7. Changelog
- 2026-10-01 — First cut: entities, migration `PlazasAndUnits` + RLS 003, service, endpoints, screens, dashboard cards.
