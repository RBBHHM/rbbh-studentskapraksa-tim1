-- Poređenje mjesečnih klasifikacija za odobrene pozicije VB_Ukupno.
-- Provjerava je li šifra 720 dosljedna po kombinaciji konto + Finrep_BS.
-- Izvještava samo zbirne brojeve. Ne izvozi matične brojeve, partije ili salda.
USE glava;
SET LOCK_TIMEOUT 5000;

;WITH Arhiva AS (
    SELECT CAST('20260930' AS date) AS presjek, Konto, Finrep_BS, FBA_BS
    FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20260930
    WHERE Finrep_BS IN ('4010100','4010101','4010102','4010103','4010104','4010105','4010106','4010109')

    UNION ALL

    SELECT CAST('20261031' AS date) AS presjek, Konto, Finrep_BS, FBA_BS
    FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20261031
    WHERE Finrep_BS IN ('4010100','4010101','4010102','4010103','4010104','4010105','4010106','4010109')
),
Sifre AS (
    SELECT
        presjek,
        NULLIF(TRIM(CONVERT(nvarchar(128), Konto)) COLLATE DATABASE_DEFAULT, '') AS konto,
        TRIM(CONVERT(nvarchar(32), Finrep_BS)) COLLATE DATABASE_DEFAULT AS finrep_bs,
        NULLIF(TRIM(CONVERT(nvarchar(32), FBA_BS)) COLLATE DATABASE_DEFAULT, '') AS fba_bs
    FROM Arhiva
),
PoKontuIPresjeku AS (
    SELECT
        konto, finrep_bs, presjek,
        COUNT_BIG(CASE WHEN fba_bs = '720' THEN 1 END) AS redovi_720,
        COUNT_BIG(CASE WHEN fba_bs <> '720' THEN 1 END) AS redovi_ostale_sifre,
        COUNT_BIG(CASE WHEN fba_bs IS NULL THEN 1 END) AS redovi_bez_sifre
    FROM Sifre
    GROUP BY konto, finrep_bs, presjek
),
PoKontu AS (
    SELECT
        konto, finrep_bs,
        COUNT(*) AS broj_presjeka,
        SUM(redovi_720) AS redovi_720,
        SUM(redovi_ostale_sifre) AS redovi_ostale_sifre,
        SUM(redovi_bez_sifre) AS redovi_bez_sifre,
        MAX(CASE WHEN redovi_720 > 0 AND redovi_ostale_sifre > 0 THEN 1 ELSE 0 END) AS mijesano_u_istom_presjeku
    FROM PoKontuIPresjeku
    GROUP BY konto, finrep_bs
),
Nalazi AS (
    SELECT
        p.*,
        CASE
            WHEN p.konto IS NULL THEN N'Konto nedostaje'
            WHEN p.mijesano_u_istom_presjeku = 1 THEN N'720 i druge šifre u istom presjeku'
            WHEN p.redovi_720 > 0 AND p.redovi_ostale_sifre > 0 THEN N'720 se razlikuje između presjeka'
            WHEN p.redovi_720 > 0 THEN N'720 među popunjenim šiframa'
            WHEN p.redovi_ostale_sifre > 0 THEN N'Druge šifre među popunjenim šiframa'
            ELSE N'Nema popunjenih FBA šifri'
        END AS nalaz
    FROM PoKontu AS p
)
SELECT
    p.finrep_bs,
    p.nalaz,
    COUNT_BIG(p.konto) AS broj_konta,
    COUNT_BIG(CASE WHEN p.konto IS NOT NULL AND p.broj_presjeka = 2 THEN 1 END) AS konta_u_oba_presjeka,
    COUNT_BIG(CASE WHEN p.konto IS NOT NULL AND k.ima_konto IS NULL THEN 1 END) AS konta_bez_veze_u_kontplanu,
    SUM(p.redovi_720) AS redovi_720,
    SUM(p.redovi_ostale_sifre) AS redovi_ostale_sifre,
    SUM(p.redovi_bez_sifre) AS redovi_bez_sifre
FROM Nalazi AS p
OUTER APPLY (
    SELECT TOP (1) 1 AS ima_konto
    FROM dbo.kontplan AS kp
    WHERE kp.konto = p.konto
      AND kp.Finrep_BS = p.finrep_bs
) AS k
GROUP BY p.finrep_bs, p.nalaz
ORDER BY p.finrep_bs, nalaz;

SET LOCK_TIMEOUT -1;
