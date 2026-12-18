-- Module 06: variants under one product join the RLS policy.
ALTER SECURITY POLICY security.TenantPolicy
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.VariantAttributes,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.VariantAttributes AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.VariantAttributes AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.VariantAttributeValues,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.VariantAttributeValues AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.VariantAttributeValues AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductVariants,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductVariants AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductVariants AFTER UPDATE,
    ADD FILTER PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductVariantValues,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductVariantValues AFTER INSERT,
    ADD BLOCK  PREDICATE security.fn_tenant_access(TenantId) ON dbo.ProductVariantValues AFTER UPDATE;
