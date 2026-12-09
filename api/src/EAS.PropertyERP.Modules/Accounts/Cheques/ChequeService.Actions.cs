using EAS.PropertyERP.Core.Accounts;
using EAS.PropertyERP.Core.Auditing;
using EAS.PropertyERP.Core.Common;
using EAS.PropertyERP.Modules.Accounts.Posting;
using Microsoft.EntityFrameworkCore;

namespace EAS.PropertyERP.Modules.Accounts.Cheques;

/// <summary>
/// Module 04 part 3 — moving a cheque on: deposit (status only), clear, bounce (reason, charges asked each time),
/// endorse to a vendor, cancel. Only the moves in <see cref="ChequeFlow"/> are accepted; each posts its own voucher.
/// </summary>
public sealed partial class ChequeService
{
    /// <summary>At most this many cheques in one "clear together".</summary>
    public const int MaxClearTogether = 200;

    public Task ActAsync(Guid id, ChequeActionCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var cheque = await LoadForActionAsync(id, ct);
        await ApplyAsync(cheque, c, ct);
    }, ct);

    /// <summary>Clears every cheque on the same date (a bank statement); all or none. Returns how many were cleared.</summary>
    public Task<int> ClearManyAsync(ClearChequesCommand c, CancellationToken ct = default) => db.InTransactionAsync(async () =>
    {
        var ids = c.Ids.Distinct().ToList();
        if (ids.Count == 0 || ids.Count > MaxClearTogether)
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, $"Choose between 1 and {MaxClearTogether} cheques.");
        foreach (var id in ids)
        {
            var cheque = await LoadForActionAsync(id, ct);
            // A deposited cheque clears into the bank it was deposited to; the chosen bank is for the rest.
            await ApplyAsync(cheque, new ChequeActionCommand(ChequeAction.Clear, c.Date, cheque.BankAccountId ?? c.BankAccountId), ct);
        }
        return ids.Count;
    }, ct);

    private async Task<Cheque> LoadForActionAsync(Guid id, CancellationToken ct)
    {
        await AccountsLock.AcquireAsync(db, TenantId, $"cheque:{id:N}", ct);   // two people moving the same cheque
        var cheque = await db.Cheques.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFound();
        await db.Entry(cheque).ReloadAsync(ct);
        if (!(await branches.GetAsync(ct)).Allows(cheque.BranchId)) throw NotFound();
        return cheque;
    }

    private async Task ApplyAsync(Cheque cheque, ChequeActionCommand c, CancellationToken ct)
    {
        if (!ChequeFlow.Allowed(cheque.Direction, cheque.Status).Contains(c.Action))
            throw new ProblemException(409, AccountsErrors.ChequeTransition,
                $"Cheque {cheque.ChequeNo} is {Words(cheque.Status)}; it cannot be {Words(ChequeFlow.Target(c.Action))}.");
        if (c.Date < cheque.EntryDate)
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, $"The date cannot be before {cheque.EntryDate:dd MMM yyyy}, when the cheque was recorded.");
        if (c.Action is ChequeAction.Deposit or ChequeAction.Clear && c.Date < cheque.ChequeDate)
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, $"Cheque {cheque.ChequeNo} is dated {cheque.ChequeDate:dd MMM yyyy}; the bank takes it from that day.");

        var received = cheque.Direction == ChequeDirection.Received;
        var type = received ? VoucherTypes.ChequeReceived : VoucherTypes.ChequeIssued;
        var party = await db.AccountNodes.AsNoTracking().FirstAsync(a => a.Id == cheque.AccountId, ct);
        var label = $"Cheque {cheque.ChequeNo} ({cheque.BankName}) {(received ? "from" : "to")} {party.Name}";
        Guid? voucherId = null;
        string? note;

        switch (c.Action)
        {
            case ChequeAction.Deposit:
            {
                var bank = await BankAccountAsync(c.BankAccountId, "Choose the bank account it was deposited to.", ct);
                cheque.BankAccountId = bank.Id;
                note = $"Deposited to {bank.Name}";
                break;
            }
            case ChequeAction.Clear when received:
            {
                var bank = await BankAccountAsync(c.BankAccountId ?? cheque.BankAccountId, "Choose the bank account it cleared into.", ct);
                var inHand = await mappings.ResolveAsync(AccountMappingKeys.ChequesInHand, ct);
                cheque.BankAccountId = bank.Id;
                voucherId = await PostAsync(cheque, type, c.Date, $"{label} cleared into {bank.Name}", [PostLine.Dr(bank.Id, cheque.Amount), PostLine.Cr(inHand.Id, cheque.Amount)], ct);
                note = $"Cleared into {bank.Name}";
                break;
            }
            case ChequeAction.Clear:
            {
                var bank = await BankAccountAsync(cheque.BankAccountId, "The cheque's bank account is missing.", ct, requireActive: false);
                var issued = await mappings.ResolveAsync(AccountMappingKeys.IssuedCheques, ct);
                voucherId = await PostAsync(cheque, type, c.Date, $"{label} paid by {bank.Name}", [PostLine.Dr(issued.Id, cheque.Amount), PostLine.Cr(bank.Id, cheque.Amount)], ct);
                note = $"Paid by {bank.Name}";
                break;
            }
            case ChequeAction.Bounce:
            {
                var reason = Required(c.Reason, "Choose why the cheque bounced.");
                var charges = Math.Round(c.Charges ?? 0, 2, MidpointRounding.AwayFromZero);
                if (charges < 0)
                    throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "Enter the bank charges, or leave them empty.");
                var holding = await mappings.ResolveAsync(received ? AccountMappingKeys.ChequesInHand : AccountMappingKeys.IssuedCheques, ct);
                List<PostLine> lines = received
                    ? [PostLine.Dr(party.Id, cheque.Amount), PostLine.Cr(holding.Id, cheque.Amount)]
                    : [PostLine.Dr(holding.Id, cheque.Amount), PostLine.Cr(party.Id, cheque.Amount)];
                note = reason;
                if (charges > 0)
                {
                    var to = c.ChargesTo ?? throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "Choose who pays the bank charges.");
                    var bank = await BankAccountAsync(received ? c.BankAccountId ?? cheque.BankAccountId : cheque.BankAccountId,
                        "Choose the bank account the charges were taken from.", ct, requireActive: false);
                    var debit = to == BounceChargesTo.Party ? party.Id : (await mappings.ResolveAsync(AccountMappingKeys.BankCharges, ct)).Id;
                    lines.Add(PostLine.Dr(debit, charges, "Bank charges on the bounced cheque"));
                    lines.Add(PostLine.Cr(bank.Id, charges, "Bank charges on the bounced cheque"));
                    note += $" · charges {charges:N2} to {(to == BounceChargesTo.Party ? party.Name : "bank charges")}";
                }
                voucherId = await PostAsync(cheque, type, c.Date, $"{label} bounced: {reason}", lines, ct);
                break;
            }
            case ChequeAction.Endorse:
            {
                var to = await PartyAccountAsync(c.ToAccountId ?? Guid.Empty, ct);
                if (to.Id == party.Id) throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, "Choose who the cheque is passed on to.");
                var inHand = await mappings.ResolveAsync(AccountMappingKeys.ChequesInHand, ct);
                cheque.EndorsedToAccountId = to.Id;
                voucherId = await PostAsync(cheque, type, c.Date, $"{label} endorsed to {to.Name}", [PostLine.Dr(to.Id, cheque.Amount), PostLine.Cr(inHand.Id, cheque.Amount)], ct);
                note = $"Endorsed to {to.Name}";
                break;
            }
            default:   // Cancel: the cheque's own voucher is reversed, so both stay in the books.
            {
                var reason = Required(c.Reason, "Enter why the cheque is cancelled.");
                voucherId = await posting.ReverseAsync(cheque.JournalEntryId, c.Date, reason, ct);
                note = reason;
                break;
            }
        }

        var before = cheque.Status;
        cheque.Status = ChequeFlow.Target(c.Action);
        db.ChequeEvents.Add(new ChequeEvent
        {
            Id = Uuid.New(), ChequeId = cheque.Id, Status = cheque.Status, Date = c.Date, Note = Clip(note, 300), JournalEntryId = voucherId,
            CreatedAt = clock.UtcNow, CreatedByUserId = ActorId,
        });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(new AuditEntry(AuditActions.ChequeStatusChanged, TenantId, ActorId, "Cheque", cheque.Id,
            new { cheque.ChequeNo, before, after = cheque.Status, c.Date, voucherId, note }), ct);
    }

    private Task<Guid> PostAsync(Cheque cheque, string type, DateOnly date, string narration, IReadOnlyList<PostLine> lines, CancellationToken ct) =>
        posting.PostAsync(new PostVoucherCommand(type, cheque.BranchId, date, Clip(narration, 500), lines, Reference(cheque), VoucherSources.Cheque, cheque.Id), ct);

    private async Task<AccountNode> BankAccountAsync(Guid? id, string missing, CancellationToken ct, bool requireActive = true)
    {
        var bank = id is { } bankId ? await db.AccountNodes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == bankId, ct) : null;
        if (bank is null || bank.Type != AccountType.Bank || !bank.IsPostable || (requireActive && (!bank.IsActive || bank.IsFrozen)))
            throw ProblemException.BadRequest(AccountsErrors.ChequeInvalid, bank is null ? missing : "Choose an active bank account.");
        return bank;
    }

    private static string Clip(string? text, int max) => text is null ? "" : text.Length <= max ? text : text[..max];

    /// <summary>InHand → "in hand", Cancelled → "cancelled".</summary>
    private static string Words(ChequeStatus status) => status == ChequeStatus.InHand ? "in hand" : status.ToString().ToLowerInvariant();
}
