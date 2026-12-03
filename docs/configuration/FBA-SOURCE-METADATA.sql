-- Metapodaci izvora potrebni za službeni FBA export.
-- Rezultati sadrže samo nazive baza, objekata, kolona i tipova.
SET LOCK_TIMEOUT 5000;

SELECT name AS baza, HAS_DBACCESS(name) AS ima_pristup
FROM sys.databases
WHERE name IN ('Default', 'defaults', 'glava', 'FinRep_db')
ORDER BY name;

DECLARE @Baza sysname;
DECLARE @SQL nvarchar(max);
DECLARE Baze CURSOR LOCAL FAST_FORWARD FOR
    SELECT name
    FROM sys.databases
    WHERE name IN ('Default', 'defaults', 'glava') AND HAS_DBACCESS(name) = 1;

OPEN Baze;
FETCH NEXT FROM Baze INTO @Baza;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @SQL = N'
        SELECT @Naziv AS baza, s.name AS shema, o.name AS objekat,
            c.name AS kolona, t.name AS tip, c.is_nullable
        FROM ' + QUOTENAME(@Baza) + N'.sys.objects AS o
        JOIN ' + QUOTENAME(@Baza) + N'.sys.schemas AS s ON s.schema_id = o.schema_id
        JOIN ' + QUOTENAME(@Baza) + N'.sys.columns AS c ON c.object_id = o.object_id
        JOIN ' + QUOTENAME(@Baza) + N'.sys.types AS t ON t.user_type_id = c.user_type_id
        WHERE o.type IN (''U'', ''V'')
          AND (o.name = ''kasnjenjaPL_dnevna''
            OR (o.name = ''alokacijaKolaterala_M'' AND c.name IN (''matbroj'', ''partija'', ''WCV_Hfx'', ''Datum_izvjestaja''))
            OR (o.name = ''RBBH_Kalendar'' AND c.name IN (''Datum'', ''Izvjestavanje'')))
        ORDER BY s.name, o.name, c.column_id;';
    EXEC sys.sp_executesql @SQL, N'@Naziv sysname', @Naziv = @Baza;
    FETCH NEXT FROM Baze INTO @Baza;
END;
CLOSE Baze;
DEALLOCATE Baze;

SET LOCK_TIMEOUT -1;
