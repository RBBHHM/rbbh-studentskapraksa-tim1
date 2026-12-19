-- Pokrenuti na DataHubu. Samo metapodaci i šifrarnik, bez podataka o klijentima.
SELECT o.name AS tabela, c.name AS kolona, t.name AS tip
FROM FinRep_db.sys.objects AS o
JOIN FinRep_db.sys.schemas AS s ON s.schema_id = o.schema_id
JOIN FinRep_db.sys.columns AS c ON c.object_id = o.object_id
JOIN FinRep_db.sys.types AS t ON t.user_type_id = c.user_type_id
WHERE s.name = 'Core' AND o.name IN ('Bilans_Stanja_Dnevni', 'Bilans_Stanja_Mjesecni')
  AND (c.name IN ('Maticni_broj','Partija','Finrep_BS','FBA_BS','saldo')
       OR c.name LIKE '%dat%' OR c.name LIKE '%period%' OR c.name LIKE '%dan%'
       OR t.name IN ('date','datetime','datetime2','smalldatetime','datetimeoffset'))
ORDER BY o.name, c.column_id;

WITH Mapiranje AS (
    SELECT DISTINCT d.Filter_Name, TRIM(CONVERT(nvarchar(128), d.Leaf_Value)) AS sifra
    FROM FinRep_db.Dimensions.DimensionFilters AS d
    JOIN (SELECT DISTINCT Filter_Name FROM FinRep_db.Dimensions.FiltersCatalog
          WHERE AliasDescription = 'Related Parties Register') AS f
      ON f.Filter_Name = d.Filter_Name
)
SELECT Filter_Name, STRING_AGG(CONVERT(nvarchar(max), COALESCE(sifra, '<NULL>')), ', ')
       WITHIN GROUP (ORDER BY sifra) AS sifre
FROM Mapiranje
GROUP BY Filter_Name
ORDER BY Filter_Name;

-- Izvorni tekst datuma, bez identifikatora i iznosa klijenata.
SELECT DISTINCT 'Dnevni' AS bilans, Datum FROM FinRep_db.Core.Bilans_Stanja_Dnevni
UNION ALL
SELECT DISTINCT 'Mjesecni', Datum FROM FinRep_db.Core.Bilans_Stanja_Mjesecni
ORDER BY bilans, Datum;

-- Posljednjih 20 vidljivih dnevnih tabela. Provjeriti naziv i dostupnost kolona.
SELECT TOP (20) t.name AS tabela, TRY_CONVERT(date, RIGHT(t.name, 8), 112) AS datum_iz_naziva,
       COUNT(DISTINCT c.name) AS broj_od_6_potrebnih_kolona
FROM FinRep_db.sys.tables t
JOIN FinRep_db.sys.schemas s ON s.schema_id = t.schema_id
LEFT JOIN FinRep_db.sys.columns c ON c.object_id = t.object_id
    AND c.name IN ('Datum','Maticni_broj','Partija','Finrep_Bs','FBA_BS','Saldo')
WHERE s.name = N'DailyHistory' AND TRY_CONVERT(date, RIGHT(t.name, 8), 112) IS NOT NULL
GROUP BY t.name
ORDER BY datum_iz_naziva DESC, t.name;
