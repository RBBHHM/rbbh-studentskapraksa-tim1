-- DataHub / SSMS. Only metadata is returned. No client records or balances.
-- Look for a usable index starting with Maticni_broj or (Datum, Maticni_broj).
-- A missing row can also indicate limited metadata visibility or a view.
SELECT s.name AS schema_name, t.name AS source_name, t.type_desc AS source_type,
       i.name AS index_name, i.type_desc AS index_type, i.is_disabled, i.has_filter,
       ic.key_ordinal, ic.is_included_column, c.name AS column_name
FROM FinRep_db.sys.objects AS t
JOIN FinRep_db.sys.schemas AS s ON s.schema_id = t.schema_id
LEFT JOIN FinRep_db.sys.indexes AS i ON i.object_id = t.object_id
LEFT JOIN FinRep_db.sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
LEFT JOIN FinRep_db.sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE s.name = 'Core' AND t.name IN ('Bilans_Stanja_Mjesecni','Bilans_Stanja_Dnevni')
ORDER BY t.name, i.index_id, ic.is_included_column, ic.key_ordinal, ic.index_column_id;
