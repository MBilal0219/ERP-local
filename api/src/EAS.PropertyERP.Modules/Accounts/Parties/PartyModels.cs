using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Modules.Accounts.Chart;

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
/// <param name="Details">Account Control form options for the ledger account (type, country, currency, sale persons…); contact details come from the profile.</param>
public sealed record CreatePartyCommand(
    PartyType Type, IReadOnlyList<PartyType> Roles, PartyProfile Profile, decimal OpeningBalance, DateOnly? OpeningDate, Guid? HeadId = null,
    AccountDetails? Details = null);

/// <param name="HeadId">Moves the ledger account under another head of the same kind; null keeps it. History stays.</param>
/// <param name="Details">Null keeps the ledger account's form options.</param>
public sealed record UpdatePartyCommand(IReadOnlyList<PartyType> Roles, PartyProfile Profile, bool IsActive, Guid? HeadId = null, AccountDetails? Details = null);
