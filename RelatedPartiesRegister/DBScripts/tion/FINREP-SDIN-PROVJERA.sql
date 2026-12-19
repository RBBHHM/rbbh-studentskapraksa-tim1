-- Read-only poređenje za jedno lice i jedan dnevni presjek. Pokrenuti na DataHubu.
-- Unijeti identifikator koji je potvrđen za provjeru i stvarni datumP presjeka.
DECLARE @datumP datetime = '2026-12-03';
DECLARE @tip char(2) = 'PL';
DECLARE @kljuc varchar(50) = '';

IF @kljuc = '' OR @tip NOT IN ('PL', 'FL')
    THROW 51000, N'Unesite potvrđeni matični broj ili JMBG i vrstu PL/FL.', 1;

;WITH Sifre AS (
    SELECT DISTINCT df.leaf_value
    FROM FinRep_db.Dimensions.DimensionFilters AS df
    WHERE EXISTS (
        SELECT 1 FROM FinRep_db.Dimensions.FiltersCatalog AS fc
        WHERE fc.FILTER_NAME = df.Filter_Name AND fc.aliasdescription = 'Related Parties Register')
), Konta AS (
    SELECT k.konto, MIN(s.leaf_value) AS Sifra,
           COUNT(DISTINCT NULLIF(TRIM(k.Finrep_BS), ''))
               + MAX(CASE WHEN NULLIF(TRIM(k.Finrep_BS), '') IS NULL THEN 1 ELSE 0 END) AS BrojMapiranja
    FROM glava.dbo.kontplan AS k
    LEFT JOIN Sifre AS s ON s.leaf_value = k.Finrep_BS
    GROUP BY k.konto
    HAVING COUNT(s.leaf_value) > 0
), Stavke AS (
    SELECT k.Sifra, k.BrojMapiranja,
           CONVERT(decimal(38,12), a.sdin) AS SDIN,
           CONVERT(decimal(38,12), a.dindug - a.dinpot) AS DugPot
    FROM glava.dbo.analstanja AS a
    JOIN Konta AS k ON k.konto = a.konto
    WHERE a.datumP = @datumP AND ((@tip = 'PL' AND a.matbroj = @kljuc) OR (@tip = 'FL' AND a.jmbg = @kljuc))
)
SELECT Sifra, COUNT_BIG(*) AS Redova,
       COUNT_BIG(CASE WHEN BrojMapiranja <> 1 THEN 1 END) AS VisemapisaniRedovi,
       COUNT_BIG(CASE WHEN SDIN IS NULL OR DugPot IS NULL OR SDIN <> DugPot THEN 1 END) AS RazlicitiRedovi,
       SUM(SDIN) AS SaldoSDIN, SUM(DugPot) AS SaldoDugPot,
       SUM(SDIN - DugPot) AS Razlika
FROM Stavke
GROUP BY Sifra
ORDER BY Sifra
OPTION (RECOMPILE);
