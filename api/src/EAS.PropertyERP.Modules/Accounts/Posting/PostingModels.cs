namespace EAS.PropertyERP.Modules.Accounts.Posting;

/// <param name="BranchId">Null = the voucher's branch. Another branch only for documents that move value between branches (stock transfers).</param>
public sealed record PostLine(Guid AccountId, decimal Debit, decimal Credit, string? Narration = null, Guid? BranchId = null)
{
    public static PostLine Dr(Guid accountId, decimal amount, string? narration = null) => new(accountId, amount, 0, narration);
    public static PostLine Cr(Guid accountId, decimal amount, string? narration = null) => new(accountId, 0, amount, narration);
}

/// <param name="BranchId">Null = the caller's selected / default branch.</param>
/// <param name="SourceType">Document that caused it (VoucherSources); null for vouchers typed by a user.</param>
public sealed record PostVoucherCommand(
    string VoucherType, Guid? BranchId, DateOnly Date, string? Narration, IReadOnlyList<PostLine> Lines,
    string? Reference = null, string? SourceType = null, Guid? SourceId = null);

/// <summary>
/// The only writer of the ledger. Every module posts through it, inside the transaction that saves its own document
/// (or in its own transaction when there is none). Vouchers are immutable: fix a mistake with a reversal.
/// </summary>
public interface IPostingService
{
    /// <summary>Refuses unbalanced vouchers, accounts that cannot be posted to, closed branches, locked periods and closed years.</summary>
    Task<Guid> PostAsync(PostVoucherCommand command, CancellationToken ct = default);

    /// <summary>Posts the opposite voucher on <paramref name="date"/> and links both.</summary>
    Task<Guid> ReverseAsync(Guid entryId, DateOnly date, string reason, CancellationToken ct = default);
}
