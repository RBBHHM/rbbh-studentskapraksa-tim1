-- Poredi kandidate za jedan DPD po klijentu s postojećim mjesečnim FinRep iznosom dana.
-- Ograničeno na 31.10.2026. Rezultat sadrži samo zbirne brojeve.
SET LOCK_TIMEOUT 5000;

DECLARE @Datum date = '20261031';

;WITH DnevniPoKlijentu AS (
    SELECT
        NULLIF(TRIM(CONVERT(varchar(50), Matbroj)), '') COLLATE DATABASE_DEFAULT AS kljuc,
        MIN(Dani) AS min_dani,
        MAX(Dani) AS max_dani,
        MIN(DaniPrag) AS min_dani_prag,
        MAX(DaniPrag) AS max_dani_prag
    FROM defaults.dbo.KasnjenjaPL_Dnevna
    WHERE Datum >= @Datum AND Datum < DATEADD(day, 1, @Datum)
    GROUP BY NULLIF(TRIM(CONVERT(varchar(50), Matbroj)), '') COLLATE DATABASE_DEFAULT
),
FinrepPoKlijentu AS (
    SELECT
        NULLIF(TRIM(CONVERT(varchar(50), Maticni_broj)), '') COLLATE DATABASE_DEFAULT AS kljuc,
        MIN(TRY_CONVERT(int, Dani_Kasnjenja_FBA)) AS min_dpd,
        MAX(TRY_CONVERT(int, Dani_Kasnjenja_FBA)) AS max_dpd
    FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20261031
    GROUP BY NULLIF(TRIM(CONVERT(varchar(50), Maticni_broj)), '') COLLATE DATABASE_DEFAULT
),
Rezultat AS (
    SELECT f.max_dpd, d.min_dani, d.max_dani, d.min_dani_prag, d.max_dani_prag,
        CASE
            WHEN f.min_dpd = f.max_dpd THEN N'Jedna vrijednost u FinRepu'
            ELSE N'Više vrijednosti u FinRepu'
        END AS finrep_vrijednosti
    FROM FinrepPoKlijentu AS f
    JOIN DnevniPoKlijentu AS d ON d.kljuc = f.kljuc
    WHERE f.max_dpd IS NOT NULL
      AND (d.min_dani <> d.max_dani OR d.min_dani_prag <> d.max_dani_prag)
)
SELECT
    finrep_vrijednosti,
    COUNT_BIG(*) AS broj_klijenata,
    COUNT_BIG(CASE WHEN max_dpd = max_dani THEN 1 END) AS poklapanje_max_Dani,
    COUNT_BIG(CASE WHEN max_dpd = max_dani_prag THEN 1 END) AS poklapanje_max_DaniPrag,
    COUNT_BIG(CASE WHEN max_dpd = min_dani THEN 1 END) AS poklapanje_min_Dani,
    COUNT_BIG(CASE WHEN max_dpd = min_dani_prag THEN 1 END) AS poklapanje_min_DaniPrag,
    COUNT_BIG(CASE WHEN max_dpd = max_dani AND max_dpd = max_dani_prag THEN 1 END) AS oba_maksimuma_se_poklapaju
FROM Rezultat
GROUP BY finrep_vrijednosti
ORDER BY finrep_vrijednosti;

SET LOCK_TIMEOUT -1;
