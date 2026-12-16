-- Pokrenuti u RelatedPartiesRegDB. Samo čitanje, bez pristupa DataHubu.
-- Poredi sadašnji registar za datum presjeka sa sačuvanim internim obračunom.
-- Izostanak iz obračuna može značiti i da postoje samo nemapirane stavke.
-- Ovaj rezultat sam po sebi ne dokazuje da u FinRepu nema zapisa.
DECLARE @datum date = '20261130', @izvjestaj bigint = NULL; -- NULL bira posljednji
DECLARE @snapshot nvarchar(max), @id bigint;
SELECT TOP (1) @snapshot = DATA_SNAPSHOT, @id = ID
FROM dbo.REPORTS
WHERE DATA_SOURCE = 'finance.monthly.parties' AND REPORT_TYPE = 'MONTHLY'
  AND IS_ACTIVE = 1 AND REPORT_DATE = @datum
  AND (@izvjestaj IS NULL OR ID = @izvjestaj)
ORDER BY CREATED_AT DESC, ID DESC;

IF ISNULL(ISJSON(@snapshot),0) = 0
    THROW 51000, N'Nema ispravnog internog izvještaja za odabrani datum i ID.', 1;
IF JSON_QUERY(@snapshot, '$.Parties') IS NULL
    THROW 51001, N'Nedostaje lista stavki u arhivi.', 1;

;WITH Registar AS (
    SELECT 'PL' AS Tip, ID, TRIM(COALESCE(BANK_CUSTOMER_NUMBER, REGISTRATION_NUMBER)) AS Kljuc
    FROM dbo.LEGAL_ENTITIES
    WHERE IS_ACTIVE = 1 AND UPPER(STATUS) = 'VERIFIED'
      AND (DATE_FROM IS NULL OR DATE_FROM < DATEADD(day,1,@datum))
      AND (DATE_TO IS NULL OR DATE_TO >= @datum)
    UNION ALL
    SELECT 'FL', ID, TRIM(JMBG)
    FROM dbo.RELATED_PERSONS
    WHERE IS_ACTIVE = 1 AND STATUS = 'Verified'
      AND (DATE_FROM IS NULL OR DATE_FROM < DATEADD(day,1,@datum))
      AND (DATE_TO IS NULL OR DATE_TO >= @datum)
), Obracun AS (
    SELECT DISTINCT Tip, Kljuc
    FROM OPENJSON(@snapshot, '$.Parties') WITH (
        Tip varchar(2) '$.Type', Kljuc nvarchar(50) '$.Customer'
    )
)
SELECT @id AS IzvjestajID, @datum AS Datum, r.Tip, r.ID AS InterniID,
       CASE WHEN NULLIF(r.Kljuc,'') IS NULL THEN N'Provjeriti ključ'
            WHEN o.Kljuc IS NULL THEN N'Bez mapiranih stavki'
            ELSE N'U obračunu' END AS Rezultat,
       COUNT(*) OVER() AS TrenutnoURegistru,
       JSON_VALUE(@snapshot,'$.RegistryClients') AS URegistruPriGenerisanju
FROM Registar r
LEFT JOIN Obracun o ON o.Tip = r.Tip AND o.Kljuc = r.Kljuc
ORDER BY CASE WHEN o.Kljuc IS NULL THEN 0 ELSE 1 END, r.Tip, r.ID;
