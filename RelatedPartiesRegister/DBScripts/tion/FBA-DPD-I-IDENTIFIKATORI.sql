-- Puni nazivi kolona za potvrđeni DPD izvor i kandidati za vezu FBA ID-a.
-- Skripta čita samo metapodatke. Nijedan rezultat ne sadrži podatke o klijentima.
SET LOCK_TIMEOUT 5000;

SELECT c.column_id AS redni_broj, c.name AS puni_naziv_kolone,
       t.name AS tip, c.max_length AS duzina, c.is_nullable
FROM defaults.sys.objects AS o
JOIN defaults.sys.schemas AS s ON s.schema_id = o.schema_id
JOIN defaults.sys.columns AS c ON c.object_id = o.object_id
JOIN defaults.sys.types AS t ON t.user_type_id = c.user_type_id
WHERE s.name = 'dbo' AND o.name = 'KasnjenjaPL_Dnevna' AND o.type IN ('U', 'V')
ORDER BY c.column_id;

DECLARE @Baza sysname, @Sql nvarchar(max);
DECLARE Baze CURSOR LOCAL FAST_FORWARD FOR
    SELECT name FROM sys.databases
    WHERE name IN ('glava', 'defaults', 'FinRep_db') AND HAS_DBACCESS(name) = 1
    ORDER BY name;

OPEN Baze;
FETCH NEXT FROM Baze INTO @Baza;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @Sql = N'
        ;WITH Kolone AS (
            SELECT s.name AS shema, o.name AS objekat, c.name AS kolona, c.column_id,
                   UPPER(REPLACE(c.name, ''_'', '''')) AS normalizovano
            FROM ' + QUOTENAME(@Baza) + N'.sys.objects AS o
            JOIN ' + QUOTENAME(@Baza) + N'.sys.schemas AS s ON s.schema_id = o.schema_id
            JOIN ' + QUOTENAME(@Baza) + N'.sys.columns AS c ON c.object_id = o.object_id
            WHERE o.type IN (''U'', ''V'')
        )
        SELECT @NazivBaze AS baza, shema, objekat,
               STRING_AGG(CONVERT(nvarchar(max), kolona), N'', '')
                   WITHIN GROUP (ORDER BY column_id) AS kolone_za_vezu
        FROM Kolone
        WHERE normalizovano IN (''FBAID'', ''IDFBA'', ''CLIENTFBAID'', ''FBACLIENTID'',
                                ''MATBROJ'', ''MATICNIBROJ'', ''JMBG'', ''PARTIJA'')
        GROUP BY shema, objekat
        HAVING MAX(CASE WHEN normalizovano IN (''FBAID'', ''IDFBA'', ''CLIENTFBAID'', ''FBACLIENTID'')
                        THEN 1 ELSE 0 END) = 1
           AND MAX(CASE WHEN normalizovano IN (''MATBROJ'', ''MATICNIBROJ'', ''JMBG'', ''PARTIJA'')
                        THEN 1 ELSE 0 END) = 1
        ORDER BY shema, objekat;';
    EXEC sys.sp_executesql @Sql, N'@NazivBaze sysname', @NazivBaze = @Baza;
    FETCH NEXT FROM Baze INTO @Baza;
END;
CLOSE Baze;
DEALLOCATE Baze;
SET LOCK_TIMEOUT -1;
