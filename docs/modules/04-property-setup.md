# M04 — Property Setup (Master Data, Plazas, Units)

**Status:** 🟦 Spec ready  **Phase:** 2 — Business modules  **Depends on:** M01, M03  **Decisions:** D1, D7, D8
**Supersedes:** [04-plazas-units.md](04-plazas-units.md) (demo placeholder of 2026-10-01 — rebuilt, not patched)

---

## 1. Purpose

A tenant describes what it has: its plazas, their floors and portions, and every unit (shop, office, kiosk, flat) with
its dimensions. This module holds **physical facts only**. Price, owner, renter and occupant are *not* here — they live in
rate cards (M04b), ownership (M07), deals (M08) and leases (M11).

## 2. Scope

**In:** master data (floor levels, portions, categories, unit types) · plazas with their floors and portions · units with
dimensions, corner / road-facing flags · external properties (a unit without a plaza) · unit codes · plan limits
(`MaxPlazas`, `MaxUnits`) · plaza scope (`UserPlazaAccess`) · platform counts of plazas and units.

**Out:** rates and standard amounts (M04b) · parties (M05) · floor maps (M06) · ownership, possession, occupancy
(M07/M08/M11) · any money field.

## 3. Data model

All tables are tenant-owned (`ITenantOwned`, named filter "Tenant", RLS script `003_property_tables.sql`, composite FKs
`(TenantId, XId) → (TenantId, Id)`). All deletes are soft (`DeletedAt`); unique indexes are filtered on `DeletedAt IS NULL`.

### 3.1 Master data (D1)

One shape for the four lists; each has its own table so foreign keys stay typed.

```csharp
public abstract class MasterItem : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;      // unique per tenant (live rows)
    public string Code { get; set; } = default!;      // short, unique per tenant, UPPERCASE A–Z 0–9, 1–6 chars
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;        // inactive = hidden from dropdowns, kept on existing records
    public DateTimeOffset CreatedAt { get; set; }  public DateTimeOffset? DeletedAt { get; set; }
}
public class FloorLevel : MasterItem { public int LevelNo { get; set; } }   // -1 Basement, 0 Ground, 1 First … (ordering + maps)
public class Portion    : MasterItem { }                                   // block / wing / side, e.g. "Block A", "Front"
public class Category   : MasterItem { }                                   // commercial class that drives pricing: Shop, Office, Kiosk, Flat
public class UnitType   : MasterItem { }                                   // descriptive type, no effect on price: Showroom, Studio, Store …
```

| Table | Example rows | Used by |
|---|---|---|
| `FloorLevels` | Basement (B1, −1), Ground (GF, 0), 1st (1F, 1) | PlazaFloor, RateCard, unit code |
| `Portions` | Block A (A), Front (FR) | PlazaPortion, Unit |
| `Categories` | Shop (SH), Office (OF), Kiosk (KS), Flat (FL) | Unit, RateCard |
| `UnitTypes` | Showroom, Studio, 2-Bed, Store room | Unit (optional) |

New tenants get a starter set from `MasterDataSeeder` inside provisioning (Basement, Ground, 1st–5th · Shop, Office,
Kiosk, Flat). The tenant can rename, add, deactivate or delete (when unused) every row.

### 3.2 Plaza, floors, portions

```csharp
public class Plaza : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public string Name { get; set; } = default!;          // unique per tenant
    public string Code { get; set; } = default!;          // unique per tenant, 2–6 chars, used in unit codes; locked once a unit exists
    public string? Address { get; set; }  public string? City { get; set; }  public string? Country { get; set; }
    public string? Notes { get; set; }  public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }  public DateTimeOffset? DeletedAt { get; set; }
}
public class PlazaFloor : ITenantOwned     // which floor levels this plaza has
{ public Guid Id; public Guid TenantId; public Guid PlazaId; public Guid FloorLevelId; public decimal? GrossAreaSqFt; }
// Unique (TenantId, PlazaId, FloorLevelId). Alternate key (TenantId, PlazaId, FloorLevelId) for unit FKs.
public class PlazaPortion : ITenantOwned   // which portions this plaza has (optional)
{ public Guid Id; public Guid TenantId; public Guid PlazaId; public Guid PortionId; }
// Unique (TenantId, PlazaId, PortionId).
```

### 3.3 Unit

```csharp
public class Unit : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public string Code { get; set; } = default!;           // generated (§5), unique per tenant
    public Guid? PlazaId { get; set; }                     // NULL = external property (§3.4)
    public Guid? FloorLevelId { get; set; }                // required when PlazaId is set; must be a PlazaFloor of that plaza
    public Guid? PortionId { get; set; }                   // optional; must be a PlazaPortion of that plaza
    public Guid CategoryId { get; set; }                   // required — drives the rate card
    public Guid? UnitTypeId { get; set; }
    public string UnitNo { get; set; } = default!;         // number within the floor, e.g. "012"; unique per (Plaza, Floor)
    public decimal? WidthFt { get; set; }  public decimal? DepthFt { get; set; }   // decimal(9,2)
    public decimal CoveredAreaSqFt { get; set; }           // decimal(18,2), > 0; suggested = Width × Depth, editable (irregular shapes)
    public bool IsCorner { get; set; }
    public bool IsRoadFacing { get; set; }                 // frontage premium applies (M04b)
    public decimal? FrontageFt { get; set; }               // length of the road-facing side, informational
    // External property only (PlazaId == null):
    public string? ExternalTitle { get; set; }  public string? Country { get; set; }  public string? City { get; set; }  public string? Location { get; set; }
    public string? Notes { get; set; }  public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }  public DateTimeOffset? DeletedAt { get; set; }
}
```

**Deliberately absent (D7, D8):** rent, sale price, status "rented/sold", owner, renter, occupant. A unit's commercial
state is *derived* later from ownership (M07), deals (M08) and leases (M11) and shown read-only on the unit screen.

DB check constraint: `(PlazaId IS NOT NULL AND FloorLevelId IS NOT NULL) OR (PlazaId IS NULL AND FloorLevelId IS NULL AND PortionId IS NULL AND ExternalTitle IS NOT NULL)`.

### 3.4 External properties

A house, plot or shop outside any plaza that the tenant still deals in. Stored as a `Unit` with `PlazaId = NULL` plus
`ExternalTitle`, `Country`, `City`, `Location`. It has a category and an area, can be owned, sold and leased like any unit,
but has **no rate card** (M04b returns "no standard amount").

## 4. Rules (non-negotiable)

1. No free text and no hard-coded lists for floor, portion, category or unit type — always a master row picked from a dropdown.
2. No money, party or status field on `Plaza` or `Unit`.
3. A unit's floor must be one of its plaza's floors; its portion one of its plaza's portions (composite FKs enforce it).
4. `CoveredAreaSqFt` is the only area used for pricing. Changing it never changes existing agreements (they hold a snapshot, D4).
5. Delete is soft and refused with 409 + reason while live dependants exist: master row used by a plaza/unit/rate card ·
   plaza with units · plaza floor with units · unit referenced by ownership, deal, lease or rate history (later modules).
   Deactivate is always allowed.
6. `Tenant.MaxPlazas` / `MaxUnits` are checked on create (409 `max_plazas_reached` / `max_units_reached`).
7. Plaza scope: a user with rows in `UserPlazaAccess` sees and edits only those plazas and their units; no rows = all
   plazas. External properties are visible to users without plaza restrictions only. (FK `UserPlazaAccess.PlazaId → Plazas` added here.)
8. Every create / update / delete writes `AuditLog` (`masterdata.*`, `plaza.*`, `unit.*`) with before/after.

## 5. Unit code format

`{PlazaCode}-{FloorCode}-{UnitNo}` → `BTC-GF-012`. With a portion: `{PlazaCode}-{PortionCode}-{FloorCode}-{UnitNo}` → `BTC-A-GF-012`.
External property: `EXT-{00001}` (per-tenant sequence).

- Generated by the server on create; the form shows a live preview.
- `UnitNo`: 1–10 chars, letters/digits; digits are left-padded to 3 (`12` → `012`).
- The code is regenerated if plaza, floor, portion or number change, and **frozen** once the unit is referenced by
  ownership, a deal or a lease (later modules); from then on those fields are locked too.

## 6. API

| Method | Route | Permission |
|---|---|---|
| GET | `/api/master/{list}` (`floor-levels`, `portions`, `categories`, `unit-types`; `?activeOnly=true` for dropdowns) | MasterData.View |
| POST · PUT · DELETE | `/api/master/{list}` · `/{id}` | MasterData.Manage |
| GET | `/api/plazas` · `/api/plazas/{id}` (with floors, portions, unit count) | Plazas.View |
| POST · PUT · DELETE | `/api/plazas` · `/{id}` | Plazas.Manage |
| PUT | `/api/plazas/{id}/floors` · `/api/plazas/{id}/portions` (replace the set; removing one in use → 409) | Plazas.Manage |
| GET | `/api/units` (paged; filters: plazaId, floorLevelId, portionId, categoryId, external, search) · `/api/units/{id}` | Units.View |
| GET | `/api/units/code-preview` (plazaId, floorLevelId, portionId, unitNo) | Units.Manage |
| POST · PUT · DELETE | `/api/units` · `/{id}` | Units.Manage |
| GET | `/api/property/summary` (plazas, units, by category, total area) | Plazas.View |

Dropdown reads (`activeOnly`) are also allowed with `Plazas.View` or `Units.View`, so a user who can edit units does not
need `MasterData.View`. Errors: RFC 7807 with `code` (`master_in_use`, `plaza_in_use`, `unit_no_taken`, `floor_not_in_plaza` …).

## 7. Angular

```
features/master-data/   master-data.routes.ts · data-access/ · pages/master-list (one page, driven by the list key)
                        · pages/master-form (new / edit) — one reusable pair for the four lists
features/plazas/        pages/plazas-list · plaza-form (details + floors + portions pickers) · plaza-detail (floors, units)
features/units/         pages/units-list (filters) · unit-form (dropdowns, live code preview, area = width × depth suggestion,
                        "Standard rent / Standard sale price" preview from M04b) · unit-detail
shared/components/      master-select (entity-select bound to a master list, creatable for users with MasterData.Manage)
```
Menu: **Property** → Plazas, Units · **Setup** → Floor levels, Portions, Categories, Unit types.

> ⚠ To confirm: the Stage 2 brief says "one reusable list + sheet pattern" for master data, but the standing rule of
> 2026-10-01 is "data entry on routed pages, never in side drawers". This spec follows the standing rule (pages). Say
> if small master lists should use a sheet/dialog instead.

## 8. Tests

- Isolation (extends T1–T15): each new table — tenant B cannot read, update or delete tenant A's rows by EF or raw SQL (RLS); cross-tenant ids → 404.
- Composite FKs: a unit cannot point at another tenant's plaza, floor level, portion or category.
- Unit floor/portion must belong to the plaza; external property rejects plaza fields and requires title.
- Unit code generation, padding, regeneration, uniqueness, external sequence.
- Delete rules: master in use, plaza with units, floor with units → 409; deactivate hides from `activeOnly`.
- Limits `MaxPlazas` / `MaxUnits`; plaza scope via `UserPlazaAccess`.
- Permissions: View vs Manage on each resource; dropdown reads with `Units.View`.

## 9. Checklist

### Backend
- [ ] Migration: drop the placeholder columns (`Floor`, `Type`, `Status`, `MonthlyRent`, `SalePrice`, `OccupantName`, `Floors`) — dev data is disposable
- [ ] Master entities + configs + `MasterDataService` (generic) + starter set in provisioning and backfill for existing tenants
- [ ] Plaza, PlazaFloor, PlazaPortion, Unit entities + configs + check constraint + composite FKs
- [ ] RLS predicates for every new table (`003` updated / `004`), `UserPlazaAccess` FK + scope filter
- [ ] Services + controllers (§6), validators, audit, limits, unit code generator
- [ ] Platform tenant detail/list: real plaza and unit counts
- [ ] Permission catalog: `MasterData.*`, `Plazas.*`, `Units.*`
- [ ] Dev seeder: demo plaza (Basement, Ground, 1st, 2nd), categories, ~20 units with real-looking dimensions

### Frontend
- [ ] Master data list + form (reusable), `master-select`
- [ ] Plazas list / form / detail, Units list / form / detail, menu + dashboard cards
- [ ] Remove the placeholder plaza and shop screens

### Tests
- [ ] §8 complete and green; full suite green

## 10. Definition of Done
- [ ] Checklist complete, all tests green (backend + frontend), light / dark / RTL checked
- [ ] No money, party or status field on Plaza / Unit; no free-text or enum business list left
- [ ] PROJECT_STATUS.md updated

## 11. Open points
- Category vs unit type: this spec treats **Category** as the pricing class and **Unit type** as an optional description. Confirm, or merge them.
- Frontage premium: applied as a yes/no "road-facing" flag (with frontage length kept for information). Confirm, or price per foot of frontage.
- Sheet vs page for master data (see §7).

## 12. Changelog
- 2026-10-01 — Spec written (Stage 1) from decisions D1, D7, D8; replaces the demo placeholder.
