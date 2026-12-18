ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.VariantAttributes,
    DROP BLOCK PREDICATE ON dbo.VariantAttributes AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.VariantAttributes AFTER UPDATE,
    DROP FILTER PREDICATE ON dbo.VariantAttributeValues,
    DROP BLOCK PREDICATE ON dbo.VariantAttributeValues AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.VariantAttributeValues AFTER UPDATE,
    DROP FILTER PREDICATE ON dbo.ProductVariants,
    DROP BLOCK PREDICATE ON dbo.ProductVariants AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductVariants AFTER UPDATE,
    DROP FILTER PREDICATE ON dbo.ProductVariantValues,
    DROP BLOCK PREDICATE ON dbo.ProductVariantValues AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.ProductVariantValues AFTER UPDATE;
