using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Parties;

/// <summary>Balance: debit positive = they owe us.</summary>
public sealed record PartyItem(
    Guid Id, string Code, PartyType Type, IReadOnlyList<PartyType> Roles, string Name, string? NameUr, string? ContactPerson, string? Phone, string? WhatsApp,
    string? Email, string? Cnic, string? Ntn, string? Strn, string? Address, string? City, decimal? CreditLimit, int? CreditDays, string? Notes,
    Guid? BranchId, Guid LedgerAccountId, string LedgerAccountCode, Guid? AdvanceAccountId, bool IsActive, decimal Balance);

public sealed record PartyProfile(
    string Name, string? NameUr, string? ContactPerson, string? Phone, string? WhatsApp, string? Email, string? Cnic, string? Ntn, string? Strn,
    string? Address, string? City, decimal? CreditLimit, int? CreditDays, string? Notes, Guid? BranchId);

/// <param name="OpeningBalance">Debit positive (they owe us), credit negative (we owe them).</param>
public sealed record CreatePartyCommand(PartyType Type, IReadOnlyList<PartyType> Roles, PartyProfile Profile, decimal OpeningBalance, DateOnly? OpeningDate);

public sealed record UpdatePartyCommand(IReadOnlyList<PartyType> Roles, PartyProfile Profile, bool IsActive);
