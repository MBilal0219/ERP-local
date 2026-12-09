using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Common;

namespace EAS.PropertyERP.Modules.Accounts.Cheques;

/// <param name="AccountId">Who gave it: the party's account (or any account that is not cash, bank or cheques).</param>
/// <param name="BankName">The bank the cheque is drawn on.</param>
public sealed record ReceiveChequeCommand(
    Guid? BranchId, Guid AccountId, string ChequeNo, string BankName, DateOnly ChequeDate, DateOnly EntryDate, decimal Amount,
    string? Narration, string? Reference);

/// <param name="AccountId">Who it is given to.</param>
/// <param name="BankAccountId">Our bank account it is drawn on.</param>
public sealed record IssueChequeCommand(
    Guid? BranchId, Guid AccountId, Guid BankAccountId, string ChequeNo, DateOnly ChequeDate, DateOnly EntryDate, decimal Amount,
    string? Narration, string? Reference);

/// <param name="Pending">Only cheques still waiting (in hand, deposited, issued).</param>
/// <param name="DueFrom">Cheque date from (inclusive).</param>
public sealed record ChequeFilter(
    ChequeDirection? Direction, ChequeStatus? Status, bool Pending, DateOnly? DueFrom, DateOnly? DueTo, Guid? AccountId, string? Search,
    int Page = 1, int PageSize = 50);

public sealed record ChequeListItem(
    Guid Id, ChequeDirection Direction, ChequeStatus Status, string ChequeNo, string BankName, DateOnly ChequeDate, DateOnly EntryDate,
    decimal Amount, Guid AccountId, string AccountCode, string AccountName, Guid? BankAccountId, string? BankAccountName,
    Guid BranchId, string BranchName, Guid JournalEntryId, string VoucherNo);

/// <summary>Totals over the visible branches, whatever the filter: what the register's cards show.</summary>
public sealed record ChequeSummary(
    int InHandCount, decimal InHandAmount, int DueCount, decimal DueAmount, int OverdueCount, decimal OverdueAmount,
    int IssuedCount, decimal IssuedAmount, int BouncedCount, decimal BouncedAmount);

public sealed record ChequeRegister(PagedResult<ChequeListItem> Page, ChequeSummary Summary);

public sealed record ChequeEventItem(
    Guid Id, ChequeStatus Status, DateOnly Date, string? Note, Guid? JournalEntryId, string? VoucherNo, string? CreatedBy, DateTimeOffset CreatedAt);

public sealed record ChequeDetails(
    Guid Id, ChequeDirection Direction, ChequeStatus Status, string ChequeNo, string BankName, DateOnly ChequeDate, DateOnly EntryDate,
    decimal Amount, Guid AccountId, string AccountCode, string AccountName, Guid? PartyId, Guid? BankAccountId, string? BankAccountName,
    Guid? EndorsedToAccountId, string? EndorsedToName, Guid BranchId, string BranchName, string? Narration, string? Reference,
    Guid JournalEntryId, string VoucherNo, string? CreatedBy, DateTimeOffset CreatedAt, IReadOnlyList<ChequeEventItem> Events);
