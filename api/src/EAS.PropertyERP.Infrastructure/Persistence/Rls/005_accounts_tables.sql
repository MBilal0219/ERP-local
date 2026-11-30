-- ERP module 03: accounting tables join the RLS policy; ledger lines can never be changed or deleted.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountNodes,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountNodes AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountNodes AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountMappings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountMappings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountMappings AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Parties,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Parties AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Parties AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.FiscalYears,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.FiscalYears AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.FiscalYears AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.FiscalPeriods,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.FiscalPeriods AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.FiscalPeriods AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.JournalEntries,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.JournalEntries AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.JournalEntries AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.JournalLines,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.JournalLines AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.JournalLines AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.VoucherSequences,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.VoucherSequences AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.VoucherSequences AFTER UPDATE;
GO
CREATE TRIGGER dbo.TR_JournalLines_Immutable ON dbo.JournalLines AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN;
    THROW 51001, 'Ledger lines cannot be changed or deleted. Post a reversing voucher.', 1;
END;
