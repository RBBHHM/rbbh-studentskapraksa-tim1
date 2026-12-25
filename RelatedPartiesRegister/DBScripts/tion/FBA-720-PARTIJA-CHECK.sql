-- Provjera izuzetka 720 na presjeku 31.10.2026.
-- Gleda ima li ista kombinacija klijenta, partije, konta i
-- FinRep pozicije istovremeno 720 i druge popunjene FBA šifre.
-- Zbirni rezultat ne prikazuje identifikatore klijenata, partije ni salda.
SET LOCK_TIMEOUT 5000;

;WITH Redovi AS (
    SELECT
        NULLIF(TRIM(CONVERT(nvarchar(128), Maticni_broj)), '') AS matbroj,
        NULLIF(TRIM(CONVERT(nvarchar(128), Partija)), '') AS partija,
        NULLIF(TRIM(CONVERT(nvarchar(128), Konto)), '') AS konto,
        TRIM(CONVERT(nvarchar(32), Finrep_BS)) AS finrep_bs,
        NULLIF(TRIM(CONVERT(nvarchar(32), FBA_BS)), '') AS fba_bs,
        TRY_CONVERT(decimal(38,12), saldo) AS iznos
    FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20261031
    WHERE Finrep_BS IN ('4010100','4010101','4010102','4010103','4010104','4010105','4010106','4010109')
),
Grupe AS (
    SELECT
        finrep_bs,
        CASE WHEN matbroj IS NULL OR partija IS NULL OR konto IS NULL THEN 1 ELSE 0 END AS nepotpun_kljuc,
        COUNT_BIG(*) AS broj_redova,
        COUNT_BIG(CASE WHEN fba_bs = '720' THEN 1 END) AS redovi_720,
        COUNT_BIG(CASE WHEN fba_bs <> '720' THEN 1 END) AS redovi_ostalo,
        COUNT_BIG(CASE WHEN fba_bs IS NULL THEN 1 END) AS redovi_bez_sifre,
        COUNT_BIG(CASE WHEN fba_bs IS NOT NULL AND iznos IS NULL THEN 1 END) AS redovi_bez_iznosa,
        SUM(CASE WHEN fba_bs = '720' THEN iznos END) AS saldo_720,
        SUM(CASE WHEN fba_bs <> '720' THEN iznos END) AS saldo_ostalo
    FROM Redovi
    GROUP BY finrep_bs, matbroj, partija, konto
)
SELECT
    finrep_bs,
    SUM(CASE WHEN nepotpun_kljuc = 1 THEN broj_redova ELSE 0 END) AS redovi_bez_potpunog_kljuca,
    SUM(redovi_bez_sifre) AS redovi_bez_fba_sifre,
    COUNT_BIG(CASE WHEN nepotpun_kljuc = 0 AND redovi_720 > 0 AND redovi_ostalo = 0 THEN 1 END) AS grupe_samo_720_medju_popunjenim,
    COUNT_BIG(CASE WHEN nepotpun_kljuc = 0 AND redovi_720 = 0 AND redovi_ostalo > 0 THEN 1 END) AS grupe_samo_ostale_medju_popunjenim,
    COUNT_BIG(CASE WHEN nepotpun_kljuc = 0 AND redovi_720 > 0 AND redovi_ostalo > 0 THEN 1 END) AS grupe_mijesane,
    COUNT_BIG(CASE WHEN nepotpun_kljuc = 0 AND redovi_720 > 0 AND redovi_ostalo > 0
                        AND redovi_bez_iznosa = 0 AND saldo_720 = saldo_ostalo THEN 1 END) AS mijesane_s_istim_zbirom,
    COUNT_BIG(CASE WHEN nepotpun_kljuc = 0 AND redovi_720 > 0 AND redovi_ostalo > 0
                        AND redovi_bez_iznosa = 0 AND saldo_720 <> saldo_ostalo THEN 1 END) AS mijesane_s_razlicitim_zbirom,
    COUNT_BIG(CASE WHEN nepotpun_kljuc = 0 AND redovi_720 > 0 AND redovi_ostalo > 0
                        AND redovi_bez_iznosa > 0 THEN 1 END) AS mijesane_s_nepotpunim_iznosima
FROM Grupe
GROUP BY finrep_bs
ORDER BY finrep_bs;

SET LOCK_TIMEOUT -1;
