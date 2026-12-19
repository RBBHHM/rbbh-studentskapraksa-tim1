-- Provjera izvora za dnevni izuzetak FBA_BS = '720'.
-- Prvi rezultat opisuje kontplan za VB Neiskorištene limite.
-- Drugi prikazuje dostupne kolone za vezu s mjesečnim FinRepom.
-- Iste šifre u obje klasifikacije same po sebi ne potvrđuju istu klasifikaciju.
SET LOCK_TIMEOUT 5000;

SELECT
    TRIM(k.Finrep_BS) AS finrep_bs,
    NULLIF(TRIM(k.IAS_FBA), '') AS ias_fba,
    COUNT_BIG(*) AS broj_redova,
    COUNT(DISTINCT NULLIF(TRIM(k.konto), '')) AS broj_konta
FROM glava.dbo.kontplan AS k
WHERE k.Finrep_BS IN ('4010103', '4010105', '4010106')
GROUP BY TRIM(k.Finrep_BS), NULLIF(TRIM(k.IAS_FBA), '')
ORDER BY finrep_bs, ias_fba;

BEGIN TRY
    ;WITH MjesecneTabele AS (
        SELECT TOP (4) t.object_id, t.name
        FROM FinRep_db.sys.tables AS t
        JOIN FinRep_db.sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE s.name = 'MonthlyHistory'
          AND t.name LIKE 'Bilans[_]stanja[_]mjesecni[_]%'
        ORDER BY t.name DESC
    )
    SELECT
        t.name AS mjesecna_tabela,
        MAX(CASE WHEN c.name = 'FBA_BS' THEN 1 ELSE 0 END) AS ima_fba_bs,
        MAX(CASE WHEN c.name = 'Finrep_BS' THEN 1 ELSE 0 END) AS ima_finrep_bs,
        MAX(CASE WHEN c.name = 'konto' THEN 1 ELSE 0 END) AS ima_konto,
        STRING_AGG(
            CASE
                WHEN c.name LIKE '%konto%' OR c.name LIKE '%account%'
                  OR c.name LIKE '%partija%' OR c.name LIKE '%maticni%'
                  OR c.name LIKE '%matbroj%' OR c.name LIKE '%fba%'
                THEN CONVERT(nvarchar(max), c.name)
            END,
            N', '
        ) WITHIN GROUP (ORDER BY c.column_id) AS kolone_za_provjeru
    FROM MjesecneTabele AS t
    LEFT JOIN FinRep_db.sys.columns AS c ON c.object_id = t.object_id
    GROUP BY t.name
    ORDER BY t.name DESC;
END TRY
BEGIN CATCH
    SELECT ERROR_NUMBER() AS greska_finrep, ERROR_MESSAGE() AS poruka;
END CATCH;

SET LOCK_TIMEOUT -1;
