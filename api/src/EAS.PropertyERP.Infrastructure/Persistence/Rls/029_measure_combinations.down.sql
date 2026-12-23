-- Module 05: undo 029.
ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.MeasureCombinations,
    DROP BLOCK PREDICATE ON dbo.MeasureCombinations AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.MeasureCombinations AFTER UPDATE,
    DROP FILTER PREDICATE ON dbo.MeasureCombinationLevels,
    DROP BLOCK PREDICATE ON dbo.MeasureCombinationLevels AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.MeasureCombinationLevels AFTER UPDATE;
