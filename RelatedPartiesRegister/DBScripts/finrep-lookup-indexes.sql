-- DataHub / SSMS. Only metadata is returned. No client records or balances.
-- Look for a usable index starting with Maticni_broj or (Datum, Maticni_broj).
-- A missing row can also indicate limited metadata visibility or a view.
DECLARE @ReportDate date = '20261130'; -- Change to the selected completed month-end.
DECLARE @ArchiveName sysname = N'Bilans_Stanja_Mjesecni_' + CONVERT(char(8), @ReportDate, 112);

SELECT s.name AS schema_name, t.name AS source_name, t.type_desc AS source_type,
       i.name AS index_name, i.type_desc AS index_type, i.is_disabled, i.has_filter,
       ic.key_ordinal, ic.is_included_column, c.name AS column_name
FROM FinRep_db.sys.objects AS t
JOIN FinRep_db.sys.schemas AS s ON s.schema_id = t.schema_id
LEFT JOIN FinRep_db.sys.indexes AS i ON i.object_id = t.object_id
LEFT JOIN FinRep_db.sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
LEFT JOIN FinRep_db.sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE (s.name = 'Core' AND t.name IN ('Bilans_Stanja_Mjesecni','Bilans_Stanja_Dnevni'))
   OR (s.name = 'MonthlyHistory' AND t.name = @ArchiveName)
ORDER BY t.name, i.index_id, ic.is_included_column, ic.key_ordinal, ic.index_column_id;

-- DPD database state; no mode changes and no elevated privileges requested.
SELECT name, state_desc, user_access_desc
FROM sys.databases WHERE name = N'defaults';

BEGIN TRY
    SELECT s.name AS schema_name, t.name AS source_name, i.name AS index_name,
           i.type_desc AS index_type, i.is_disabled, i.has_filter, ic.key_ordinal,
           ic.is_included_column, c.name AS column_name
    FROM defaults.sys.objects AS t
    JOIN defaults.sys.schemas AS s ON s.schema_id = t.schema_id
    LEFT JOIN defaults.sys.indexes AS i ON i.object_id = t.object_id
    LEFT JOIN defaults.sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    LEFT JOIN defaults.sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE s.name = N'dbo' AND t.name = N'KasnjenjaPL_Dnevna'
    ORDER BY i.index_id, ic.is_included_column, ic.key_ordinal, ic.index_column_id;
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS dpd_metadata_error_number;
END CATCH;
