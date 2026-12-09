using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Accounts;

public enum ChequeDirection { Received = 1, Issued = 2 }

/// <summary>
/// Where a cheque is now. Received: InHand → Deposited → Cleared / Bounced, or Endorsed to a vendor, or Cancelled.
/// Issued: Issued → Cleared / Bounced / Cancelled.
/// </summary>
public enum ChequeStatus { InHand = 1, Deposited = 2, Cleared = 3, Bounced = 4, Endorsed = 5, Cancelled = 6, Issued = 7 }

/// <summary>What can be done to a cheque. Which ones are allowed depends on its direction and status (<see cref="ChequeFlow"/>).</summary>
public enum ChequeAction { Deposit = 1, Clear = 2, Bounce = 3, Endorse = 4, Cancel = 5 }

/// <summary>Bank charges on a bounced cheque go to the party (they pay them) or to our bank charges expense.</summary>
public enum BounceChargesTo { Party = 1, Expense = 2 }

/// <summary>The allowed moves (as in eas-accounts' cheque lifecycle): checked on the server, shown as buttons on the client.</summary>
public static class ChequeFlow
{
    public static IReadOnlyList<ChequeAction> Allowed(ChequeDirection direction, ChequeStatus status) => (direction, status) switch
    {
        (ChequeDirection.Received, ChequeStatus.InHand) =>
            [ChequeAction.Deposit, ChequeAction.Clear, ChequeAction.Bounce, ChequeAction.Endorse, ChequeAction.Cancel],
        (ChequeDirection.Received, ChequeStatus.Deposited) => [ChequeAction.Clear, ChequeAction.Bounce],
        (ChequeDirection.Issued, ChequeStatus.Issued) => [ChequeAction.Clear, ChequeAction.Bounce, ChequeAction.Cancel],
        _ => [],
    };

    public static ChequeStatus Target(ChequeAction action) => action switch
    {
        ChequeAction.Deposit => ChequeStatus.Deposited,
        ChequeAction.Clear => ChequeStatus.Cleared,
        ChequeAction.Bounce => ChequeStatus.Bounced,
        ChequeAction.Endorse => ChequeStatus.Endorsed,
        _ => ChequeStatus.Cancelled,
    };
}

/// <summary>
/// A cheque received from or given to a party (module 04). Its money sits in "Cheques in hand" or "Issued cheques"
/// until it clears; every step is its own voucher through the posting service and a row in <see cref="Events"/>.
/// </summary>
public class Cheque : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public ChequeDirection Direction { get; set; }
    public ChequeStatus Status { get; set; }
    public string ChequeNo { get; set; } = default!;
    /// <summary>The bank the cheque is drawn on (received) or our bank account's name (issued).</summary>
    public string BankName { get; set; } = default!;
    /// <summary>Issued: our bank account it is drawn on. Received: the bank it was deposited to / cleared into.</summary>
    public Guid? BankAccountId { get; set; }
    /// <summary>The other side: the party's ledger account (or any non cash/bank account).</summary>
    public Guid AccountId { get; set; }
    public Guid? PartyId { get; set; }
    /// <summary>Received cheque passed on to a vendor.</summary>
    public Guid? EndorsedToAccountId { get; set; }
    /// <summary>The date written on the cheque: the earliest it can be cashed (post-dated when later than EntryDate).</summary>
    public DateOnly ChequeDate { get; set; }
    /// <summary>The day it was received or handed over.</summary>
    public DateOnly EntryDate { get; set; }
    public decimal Amount { get; set; }
    public string? Narration { get; set; }
    public string? Reference { get; set; }
    /// <summary>The voucher that recorded receiving / issuing it.</summary>
    public Guid JournalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public List<ChequeEvent> Events { get; set; } = [];

    /// <summary>Still waiting: money not yet in (or out of) the bank.</summary>
    public static readonly ChequeStatus[] Pending = [ChequeStatus.InHand, ChequeStatus.Deposited, ChequeStatus.Issued];
}

/// <summary>One step in a cheque's life: the status it moved to, when, why, and the voucher it posted (if any).</summary>
public class ChequeEvent : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ChequeId { get; set; }
    public ChequeStatus Status { get; set; }
    public DateOnly Date { get; set; }
    public string? Note { get; set; }
    public Guid? JournalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
}
