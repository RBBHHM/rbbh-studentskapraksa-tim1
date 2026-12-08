-- Pokrenuti u bazi glava. Skripta čita definicije, ne izvršava procedure.
SELECT DB_NAME() AS trenutna_baza;

-- 1 izdvaja FBA. Postaviti na 0 za provjeru i obje Kamakura procedure.
DECLARE @SamoFba bit = 1;

SELECT wanted.naziv AS procedura,
       CASE WHEN p.object_id IS NULL THEN N'Nije vidljiva u ovoj bazi'
            WHEN m.definition IS NULL THEN N'Definicija nije vidljiva'
            ELSE N'Definicija je vidljiva' END AS status_definicije
FROM (VALUES (N'prc_KamakuraVSBB_po_ID'),
             (N'prc_KamakuraVSBB_po_kontu'),
             (N'prcIAS_Eksponiranost_FBA')) AS wanted(naziv)
LEFT JOIN sys.procedures AS p
  ON p.schema_id = SCHEMA_ID(N'dbo')
 AND LOWER(p.name) = LOWER(wanted.naziv)
LEFT JOIN sys.sql_modules AS m ON m.object_id = p.object_id
ORDER BY wanted.naziv;

;WITH Definicije AS (
    SELECT p.object_id, p.name AS procedura,
           REPLACE(REPLACE(m.definition, NCHAR(13) + NCHAR(10), NCHAR(10)),
                   NCHAR(13), NCHAR(10)) + NCHAR(10) AS tekst
    FROM sys.procedures AS p
    JOIN sys.sql_modules AS m ON m.object_id = p.object_id
    WHERE p.schema_id = SCHEMA_ID(N'dbo')
      AND LOWER(p.name) IN (N'prc_kamakuravsbb_po_id', N'prc_kamakuravsbb_po_kontu',
                            N'prcias_eksponiranost_fba')
      AND (@SamoFba = 0 OR LOWER(p.name) = N'prcias_eksponiranost_fba')
      AND m.definition IS NOT NULL
), Granice AS (
    SELECT object_id, procedura, tekst, 1 AS red, CONVERT(bigint, 1) AS pocetak,
           CHARINDEX(NCHAR(10), tekst) AS kraj
    FROM Definicije
    UNION ALL
    SELECT object_id, procedura, tekst, red + 1, kraj + 1,
           CHARINDEX(NCHAR(10), tekst, kraj + 1)
    FROM Granice
    WHERE kraj > 0 AND kraj < LEN(tekst)
), Linije AS (
    SELECT object_id, procedura, red,
           SUBSTRING(tekst, pocetak, CASE WHEN kraj >= pocetak THEN kraj - pocetak ELSE 0 END) AS sql_red
    FROM Granice
), Pogoci AS (
    SELECT object_id, red
    FROM Linije
    WHERE (LOWER(procedura) = N'prcias_eksponiranost_fba' AND red BETWEEN 75 AND 96)
       OR LOWER(sql_red) LIKE N'%@datum%'
       OR LOWER(sql_red) LIKE N'%@tabelastanja%'
       OR LOWER(sql_red) LIKE N'%@tabelakomitent%'
       OR LOWER(sql_red) LIKE N'%analstanj%'
       OR LOWER(sql_red) LIKE N'%anal[_]promet%'
       OR LOWER(sql_red) LIKE N'%datum[_]val%'
       OR LOWER(sql_red) LIKE N'%eomonth%'
       OR LOWER(sql_red) LIKE N'%dindug%'
       OR LOWER(sql_red) LIKE N'%dinpot%'
       OR LOWER(sql_red) LIKE N'%sal[_]bam%'
       OR LOWER(sql_red) LIKE N'%sdin%'
)
-- Za cijeli tekst kopirati ćeliju sql_red (Ctrl+C) u novi prozor u SSMS-u.
-- Druga opcija je klik na sql_red_xml. Pregledati lokalno, bez izvršavanja.
-- Za analizu proslijediti samo relevantne izraze, uz izostavljanje
-- identifikatora klijenata i drugih osjetljivih literala.
SELECT l.procedura, l.red, l.sql_red,
       (SELECT l.sql_red AS [text()] FOR XML PATH('sql'), TYPE) AS sql_red_xml
FROM Linije AS l
WHERE NULLIF(LTRIM(RTRIM(l.sql_red)), N'') IS NOT NULL
  AND EXISTS (
    SELECT 1 FROM Pogoci AS p
    WHERE p.object_id = l.object_id AND l.red BETWEEN p.red - 2 AND p.red + 2
)
ORDER BY l.procedura, l.red
OPTION (MAXRECURSION 0);
