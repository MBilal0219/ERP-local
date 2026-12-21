namespace EAS.PropertyERP.Modules.Accounts;

public static class AccountsErrors
{
    public const string AccountNotFound = "account_not_found";
    public const string TaxInvalid = "tax_invalid";
    public const string TaxRateNotFound = "tax_rate_not_found";
    public const string AccountNameTaken = "account_name_taken";
    public const string AccountParentInvalid = "account_parent_invalid";
    public const string AccountTooDeep = "account_too_deep";
    public const string AccountCodesFull = "account_codes_full";
    public const string AccountSystem = "account_system_locked";
    public const string AccountInUse = "account_in_use";
    public const string AccountParty = "account_belongs_to_party";
    public const string AccountMapped = "account_mapped";
    public const string AccountNotPostable = "account_not_postable";
    public const string AccountTypeInvalid = "account_type_invalid";
    public const string PartyHeadInvalid = "party_head_invalid";
    public const string AccountStructureInvalid = "account_structure_invalid";
    public const string AccountDetailsInvalid = "account_details_invalid";
    public const string AccountControlInvalid = "account_control_invalid";
    public const string MigrationStale = "account_migration_stale";
    public const string MigrationBlocked = "account_migration_blocked";
    public const string MasterNotFound = "account_master_not_found";
    public const string MasterNameTaken = "account_master_name_taken";
    public const string MasterInUse = "account_master_in_use";
    public const string MappingUnknown = "mapping_unknown";
    public const string MappingInvalid = "mapping_invalid";
    public const string MappingMissing = "mapping_missing";
    public const string PartyNotFound = "party_not_found";
    public const string PartyNameTaken = "party_name_taken";
    public const string PartyInUse = "party_in_use";
    public const string PartyTypeLocked = "party_type_locked";
    public const string FiscalYearNotFound = "fiscal_year_not_found";
    public const string FiscalYearOverlap = "fiscal_year_overlap";
    public const string FiscalYearClosed = "fiscal_year_closed";
    public const string PeriodLocked = "period_locked";
    public const string VoucherNotFound = "voucher_not_found";
    public const string VoucherUnbalanced = "voucher_unbalanced";
    public const string VoucherInvalid = "voucher_invalid";
    public const string VoucherAlreadyReversed = "voucher_already_reversed";
    public const string VoucherIsReversal = "voucher_is_reversal";
    public const string VoucherFromDocument = "voucher_from_document";
    public const string VoucherNumberTaken = "voucher_number_taken";
    public const string ChequeNotFound = "cheque_not_found";
    public const string ChequeInvalid = "cheque_invalid";
    public const string ChequeDuplicate = "cheque_duplicate";
    public const string ChequeTransition = "cheque_transition_invalid";
}
