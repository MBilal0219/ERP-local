ALTER SECURITY POLICY security.TenantPolicy
    DROP FILTER PREDICATE ON dbo.DocumentSeries,
    DROP BLOCK PREDICATE ON dbo.DocumentSeries AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.DocumentSeries AFTER UPDATE,
    DROP FILTER PREDICATE ON dbo.DocumentSeriesCounters,
    DROP BLOCK PREDICATE ON dbo.DocumentSeriesCounters AFTER INSERT,
    DROP BLOCK PREDICATE ON dbo.DocumentSeriesCounters AFTER UPDATE;
