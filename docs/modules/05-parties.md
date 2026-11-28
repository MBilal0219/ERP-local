# M05 — Parties

**Status:** 🟦 Spec ready  **Phase:** 2 — Business modules  **Depends on:** M01, M03  **Decisions:** D1, D8

---

## 1. Purpose

One register of every person and company the tenant deals with: buyers, sellers, renters, owners and partners. A party is
entered **once** and reused everywhere (ownership, deals, leases, receipts), so a person's whole history is in one place.

Naming: the customer organization is the "Tenant"; a person who rents a unit is a **Renter**. Never mix the two.

## 2. Scope

**In:** party register (person / company) · contact details · CNIC with masking · role flags · contact persons of a company ·
duplicate detection · the tenant's own business as a party ("self") · party picker for other modules.

**Out:** what a party owns, owes or rents (M07, M08, M09, M11) · party statements (M17) · documents (M16).

## 3. Data model (tenant-owned, RLS, soft delete)

```csharp
public enum PartyKind { Person = 1, Company = 2 }      // system concept → enum

public class Party : ITenantOwned
{
    public Guid Id { get; set; }  public Guid TenantId { get; set; }
    public PartyKind Kind { get; set; }
    public string Code { get; set; } = default!;           // P-00001, per-tenant sequence, shown on documents
    public string Name { get; set; } = default!;           // person name or company name
    public string? FatherOrHusbandName { get; set; }       // person
    public string? Cnic { get; set; }                      // person; stored as 13 digits (no dashes)
    public string? Ntn { get; set; }  public string? RegistrationNo { get; set; }   // company / taxpayer
    public string? Phone { get; set; }                     // primary; stored normalized (digits, leading +country)
    public string? AltPhone { get; set; }  public string? Email { get; set; }
    public string? Address { get; set; }  public string? City { get; set; }  public string? Country { get; set; }
    // One party, many roles (flags):
    public bool IsBuyer { get; set; }  public bool IsSeller { get; set; }  public bool IsRenter { get; set; }
    public bool IsOwner { get; set; }  public bool IsPartner { get; set; }
    public bool IsSelf { get; set; }                       // the tenant's own business entity (company-owned units, D9)
    public string? Notes { get; set; }  public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }  public Guid CreatedByUserId { get; set; }  public DateTimeOffset? DeletedAt { get; set; }
}
// Unique (TenantId, Code); unique (TenantId, Cnic) where Cnic is not null and not deleted; index (TenantId, Phone).

public class PartyContact : ITenantOwned       // contact persons of a company (or extra contacts of a person)
{ public Guid Id; public Guid TenantId; public Guid PartyId; public string Name; public string? Designation; public string? Phone; public string? Email; public bool IsPrimary; }
```

`IsSelf`: provisioning creates one company party named after the tenant with `IsSelf = true`, `IsOwner = true`. It is the
owner of company-owned units in M07 and the lessor on company leases. It cannot be deleted; more self-entities may be added.

## 4. Rules (non-negotiable)

### 4.1 Roles
- Roles are flags on the one party record — never a second record for the same person in another role.
- A flag is set by the user, and automatically when the party first takes that role (buyer/seller in a deal, renter in a
  lease, owner in an ownership record, partner in M15). A flag cannot be cleared while the party is used in that role.
- A party must have at least one role flag (or `IsSelf`).

### 4.2 CNIC
- Format: 13 digits; entered as `35202-1234567-1` or plain digits; stored without dashes; validated on length and digits only.
- **Masked everywhere by default:** API returns `cnicMasked = "35202-*******-1"` (first 5 and last digit). The full
  number is returned only by `GET /api/parties/{id}/cnic`, which needs `Parties.ViewCnic` and writes audit `party.cnic.viewed`.
- Entering or changing a CNIC needs `Parties.Manage` (the user typing it obviously sees it); afterwards it is masked again.
- Search by CNIC works for an **exact** 13-digit match only, without revealing the number in the result.
- CNIC is never written to logs or audit `ChangesJson` (audit stores "cnic changed": true).

### 4.3 Duplicate detection
- **CNIC:** exact match with another live party → hard stop, 409 `party_cnic_exists` with the existing party's id, name and code.
- **Phone (primary or alternate):** match → soft warning. Create/update returns 409 `party_possible_duplicate` with the
  matches unless the request carries `confirmDuplicate: true` (family members and companies share phones).
- `GET /api/parties/duplicates?cnic=&phone=` lets the form warn while the user types.

### 4.4 Other
- Person requires Name; company requires Name. Phone or CNIC is recommended, not required (a warning, not a block).
- Delete is soft and refused (409 `party_in_use`) once the party is referenced by ownership, a deal, a lease, a receipt or a
  partner record; deactivate is always allowed and hides the party from pickers.
- Every create / update / delete / CNIC view writes `AuditLog`.

## 5. API

| Method | Route | Permission |
|---|---|---|
| GET | `/api/parties` (paged; search by name, code, phone, exact CNIC; filters: role, kind, active) | Parties.View |
| GET | `/api/parties/lookup` (search, role → id, code, name, masked CNIC, phone — for pickers) | Parties.View |
| GET | `/api/parties/{id}` (masked CNIC, contacts, role flags) | Parties.View |
| GET | `/api/parties/{id}/cnic` (full CNIC, audited) | Parties.ViewCnic |
| GET | `/api/parties/duplicates` | Parties.Manage |
| POST · PUT · DELETE | `/api/parties` · `/{id}` (contacts saved with the party) | Parties.Manage |

`Parties.ViewCnic` is not a `*.View` code, so the Viewer role does **not** get it by default; Admin does.

## 6. Angular

```
features/parties/   pages/parties-list (search, role chips, masked CNIC column)
                    pages/party-form (new / edit: kind switch, details, role checkboxes, contacts; duplicate warnings inline)
                    pages/party-detail (details, masked CNIC with "Show" for Parties.ViewCnic, roles; later tabs: owns, rents, deals, ledger)
                    components/cnic-field (input mask 00000-0000000-0), duplicate-warning
shared/components/  party-select (entity-select on /api/parties/lookup, role filter; quick-create with name + phone → opens full form later)
```
Menu: **Parties**. CNIC and phone render LTR (`bidi-ltr`).

## 7. Tests

- CNIC masking: list, detail and lookup never contain the full number; `/cnic` without `Parties.ViewCnic` → 403; with it → full number + audit row.
- CNIC not present in audit `ChangesJson` or logs.
- Duplicate CNIC → 409 with the existing party; phone duplicate → 409 unless `confirmDuplicate`; dashes/spaces normalised before comparing.
- One party with several role flags; a flag in use cannot be cleared; at least one role required.
- `IsSelf` party created by provisioning; cannot be deleted.
- Delete rules; deactivate hides from lookup.
- Isolation: tenant B cannot read tenant A's parties; the same CNIC may exist in two tenants.
- Permissions: View vs Manage vs ViewCnic.

## 8. Checklist

### Backend
- [ ] `Party`, `PartyContact` entities + configs + migration + RLS predicates
- [ ] `PartyService` (CRUD, code sequence, normalisation, duplicate checks, role-flag rules), masking in DTO mapping
- [ ] Endpoints (§5), validators, audit (incl. `party.cnic.viewed`)
- [ ] Permission catalog: `Parties.View`, `Parties.Manage`, `Parties.ViewCnic`
- [ ] Self party in provisioning + backfill for existing tenants
- [ ] Dev seeder: 10 parties (persons and companies, mixed roles)

### Frontend
- [ ] Parties list / form / detail, `cnic-field`, `party-select`
- [ ] Masked CNIC with permission-gated "Show"

### Tests
- [ ] §7 complete and green

## 9. Definition of Done
- [ ] Checklist complete, tests green
- [ ] No endpoint, log line or audit row exposes a full CNIC without `Parties.ViewCnic`
- [ ] PROJECT_STATUS.md updated

## 10. Open points
- CNIC is stored as plain digits (needed for exact search and duplicate detection), protected by tenant isolation and API
  masking. Column encryption at rest can be added later (hash column for matching) — say if it is required now.
- Foreign nationals: passport number instead of CNIC? Not included; a free "Other ID" field can be added if needed.

## 11. Changelog
- 2026-10-01 — Spec written (Stage 1).
