-- Undo 032.
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.PricePolicyVersions,
    DROP BLOCK PREDICATE ON dbo.PricePolicyVersions AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.PricePolicyVersions AFTER UPDATE,
    DROP FILTER PREDICATE ON dbo.PricePolicyRates,
    DROP BLOCK PREDICATE ON dbo.PricePolicyRates AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.PricePolicyRates AFTER UPDATE;
