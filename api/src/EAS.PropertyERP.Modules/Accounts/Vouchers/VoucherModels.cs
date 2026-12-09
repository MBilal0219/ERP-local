using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Modules.Accounts.Posting;

namespace EAS.PropertyERP.Modules.Accounts.Vouchers;

public sealed record VoucherFilter(string? Type, DateOnly? From, DateOnly? To, string? Search, Guid? PartyId, int Page = 1, int PageSize = 50);

public sealed record VoucherListItem(
    Guid Id, string VoucherNo, string VoucherType, DateOnly Date, string? Narration, string? Reference, decimal Amount, JournalStatus Status,
    bool IsReversal, Guid BranchId, string BranchName, string? CreatedBy, DateTimeOffset CreatedAt);

public sealed record VoucherLine(int LineNo, Guid AccountId, string AccountCode, string AccountName, decimal Debit, decimal Credit, string? Narration);

public sealed record VoucherRef(Guid Id, string VoucherNo);

public sealed record VoucherDetails(
    Guid Id, string VoucherNo, string VoucherType, DateOnly Date, string? Narration, string? Reference, decimal Amount, JournalStatus Status,
    Guid BranchId, string BranchName, string? SourceType, Guid? SourceId, string? CreatedBy, DateTimeOffset CreatedAt,
    VoucherRef? ReversalOf, VoucherRef? ReversedBy, string? ReversalReason, bool CanReverse, IReadOnlyList<VoucherLine> Lines);

public sealed record SaveVoucherCommand(
    string VoucherType, Guid? BranchId, DateOnly Date, string? Narration, string? Reference, IReadOnlyList<PostLine> Lines);

/// <param name="Balances">Each line account's balance till today (debit positive), only when Account Control's
/// "Day Book print: party balance" is on (as in eas-accounts); otherwise empty.</param>
public sealed record VoucherPrint(
    string CompanyName, string BranchName, string? BranchAddress, string? BranchPhone, VoucherDetails Voucher, bool ShowBalance,
    IReadOnlyDictionary<Guid, decimal> Balances);
