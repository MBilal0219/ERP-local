using EAS.PropertyERP.Core.Accounts;

namespace EAS.PropertyERP.Modules.Accounts.Parties;

/// <summary>Balance: debit positive = they owe us.</summary>
public sealed record PartyItem(
    Guid Id, string Code, PartyType Type, IReadOnlyList<PartyType> Roles, string Name, string? NameUr, string? ContactPerson, string? Phone, string? WhatsApp,
    string? Email, string? Cnic, string? Ntn, string? Strn, string? Address, string? City, decimal? CreditLimit, int? CreditDays, string? Notes,
    Guid? BranchId, Guid LedgerAccountId, string LedgerAccountCode, Guid HeadId, string HeadName, Guid? AdvanceAccountId, bool IsActive, decimal Balance);

public sealed record PartyProfile(
    string Name, string? NameUr, string? ContactPerson, string? Phone, string? WhatsApp, string? Email, string? Cnic, string? Ntn, string? Strn,
    string? Address, string? City, decimal? CreditLimit, int? CreditDays, string? Notes, Guid? BranchId);

/// <param name="OpeningBalance">Debit positive (they owe us), credit negative (we owe them).</param>
/// <param name="HeadId">The head the ledger account goes under (e.g. "Export customers"); null = the head in Account mappings.</param>
public sealed record CreatePartyCommand(
    PartyType Type, IReadOnlyList<PartyType> Roles, PartyProfile Profile, decimal OpeningBalance, DateOnly? OpeningDate, Guid? HeadId = null);

/// <param name="HeadId">Moves the ledger account under another head of the same kind; null keeps it. History stays.</param>
public sealed record UpdatePartyCommand(IReadOnlyList<PartyType> Roles, PartyProfile Profile, bool IsActive, Guid? HeadId = null);
