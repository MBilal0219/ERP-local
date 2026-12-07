-- Account Control: settings, account classes, countries, currencies and sale persons join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountControlSettings,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountControlSettings AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountControlSettings AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountClasses,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountClasses AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountClasses AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Countries,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Countries AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Countries AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.Currencies,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Currencies AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.Currencies AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountSalePersons,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountSalePersons AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.AccountSalePersons AFTER UPDATE;
