-- Read-only. Pokrenuti na kopiji baze registra. Rezultati ne sadrže vrijednosti identifikatora.
SET NOCOUNT ON;
SET LOCK_TIMEOUT 5000;

SELECT N'RELATED_PERSONS' AS Tabela, COUNT_BIG(*) AS Ukupno,
       COUNT_BIG(CASE WHEN IS_ACTIVE = 1 THEN 1 END) AS Aktivno
FROM dbo.RELATED_PERSONS
UNION ALL
SELECT N'FAMILY_MEMBERS', COUNT_BIG(*), COUNT_BIG(CASE WHEN IS_ACTIVE = 1 THEN 1 END)
FROM dbo.FAMILY_MEMBERS
UNION ALL
SELECT N'LEGAL_ENTITIES', COUNT_BIG(*), COUNT_BIG(CASE WHEN IS_ACTIVE = 1 THEN 1 END)
FROM dbo.LEGAL_ENTITIES;

WITH Identiteti AS (
    SELECT N'RELATED_PERSONS' AS Izvor, IS_ACTIVE, JMBG COLLATE DATABASE_DEFAULT AS JMBG,
           FBA_ID COLLATE DATABASE_DEFAULT AS FBA_ID, PASSPORT_NUMBER COLLATE DATABASE_DEFAULT AS PASSPORT_NUMBER
    FROM dbo.RELATED_PERSONS
    UNION ALL
    SELECT N'FAMILY_MEMBERS', IS_ACTIVE, JMBG COLLATE DATABASE_DEFAULT,
           FBA_ID COLLATE DATABASE_DEFAULT, PASSPORT_NUMBER COLLATE DATABASE_DEFAULT
    FROM dbo.FAMILY_MEMBERS
), Grupe AS (
    SELECT v.Tip, COUNT_BIG(*) AS BrojRedova,
           COUNT_BIG(CASE WHEN i.IS_ACTIVE = 1 THEN 1 END) AS AktivniRedovi,
           COUNT(DISTINCT i.Izvor) AS BrojIzvora
    FROM Identiteti AS i
    CROSS APPLY (VALUES (N'JMBG', i.JMBG), (N'FBA_ID', i.FBA_ID),
                        (N'PASSPORT_NUMBER', i.PASSPORT_NUMBER)) AS v(Tip, Vrijednost)
    WHERE NULLIF(TRIM(v.Vrijednost), '') IS NOT NULL
    GROUP BY v.Tip, UPPER(TRIM(v.Vrijednost))
    HAVING COUNT_BIG(*) > 1
)
SELECT Tip, COUNT_BIG(*) AS GrupeSaViseRedova,
       COUNT_BIG(CASE WHEN AktivniRedovi > 1 THEN 1 END) AS GrupeSaViseAktivnih,
       COUNT_BIG(CASE WHEN BrojIzvora > 1 THEN 1 END) AS GrupeIzObjeTabele
FROM Grupe
GROUP BY Tip;

SELECT OBJECT_SCHEMA_NAME(f.parent_object_id) AS Shema,
       OBJECT_NAME(f.parent_object_id) AS ZavisnaTabela, f.name AS StraniKljuc,
       OBJECT_NAME(f.referenced_object_id) AS ReferenciranaTabela, f.is_not_trusted
FROM sys.foreign_keys AS f
WHERE OBJECT_NAME(f.parent_object_id) IN ('RELATED_PERSONS', 'FAMILY_MEMBERS', 'LEGAL_ENTITIES')
   OR OBJECT_NAME(f.referenced_object_id) IN ('RELATED_PERSONS', 'FAMILY_MEMBERS', 'LEGAL_ENTITIES')
ORDER BY ZavisnaTabela, StraniKljuc;

SELECT OBJECT_NAME(c.object_id) AS Tabela, c.name AS Kolona, c.collation_name, c.is_nullable
FROM sys.columns AS c
WHERE OBJECT_NAME(c.object_id) IN ('RELATED_PERSONS', 'FAMILY_MEMBERS', 'LEGAL_ENTITIES')
  AND c.name IN ('JMBG', 'FBA_ID', 'PASSPORT_NUMBER')
ORDER BY Tabela, Kolona;

SELECT OBJECT_NAME(i.object_id) AS Tabela, i.name AS Indeks, i.is_unique, i.filter_definition
FROM sys.indexes AS i
WHERE OBJECT_NAME(i.object_id) IN ('RELATED_PERSONS', 'FAMILY_MEMBERS', 'LEGAL_ENTITIES')
  AND i.name IS NOT NULL
ORDER BY Tabela, Indeks;
