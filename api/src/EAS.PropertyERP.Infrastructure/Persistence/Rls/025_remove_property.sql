-- The property module is removed: UserPlazaAccess leaves the RLS policy before its table is dropped
-- (Plazas and Units leave through 003_property_tables.down.sql).
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.UserPlazaAccess,
    DROP BLOCK PREDICATE ON dbo.UserPlazaAccess AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.UserPlazaAccess AFTER UPDATE;
