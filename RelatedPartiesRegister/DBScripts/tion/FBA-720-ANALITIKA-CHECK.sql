-- Poređenje historijske analitike s mjesečnom klasifikacijom 720.
-- Uzima do tri nenulta primjera po svakoj poziciji iz VB_Ukupno.
-- Pozicija bez primjera s potpunim ključem dobija nalaz s brojem 0.
-- Rezultat prikazuje zbirne brojeve bez klijentskih identifikatora i salda.
USE glava;
SET LOCK_TIMEOUT 5000;

DECLARE @DatumIzvjestaja date = '20261031';

;WITH Pozicije AS (
    SELECT finrep_bs
    FROM (VALUES
        ('4010100'), ('4010101'), ('4010102'), ('4010103'),
        ('4010104'), ('4010105'), ('4010106'), ('4010109')
    ) AS v(finrep_bs)
),
Arhiva AS (
    SELECT
        NULLIF(TRIM(CONVERT(varchar(128), Maticni_broj)) COLLATE DATABASE_DEFAULT, '') AS matbroj,
        NULLIF(TRIM(CONVERT(varchar(128), Partija)) COLLATE DATABASE_DEFAULT, '') AS partija,
        NULLIF(TRIM(CONVERT(varchar(128), Konto)) COLLATE DATABASE_DEFAULT, '') AS konto,
        TRIM(CONVERT(varchar(32), Finrep_BS)) COLLATE DATABASE_DEFAULT AS finrep_bs,
        NULLIF(TRIM(CONVERT(varchar(32), FBA_BS)), '') AS fba_bs,
        TRY_CONVERT(decimal(38,12), saldo) AS iznos
    FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20261031
    WHERE Finrep_BS IN (SELECT finrep_bs FROM Pozicije)
),
PoPartiji AS (
    SELECT
        matbroj, partija, konto, finrep_bs,
        SUM(CASE WHEN fba_bs = '720' THEN iznos END) AS saldo_720,
        SUM(CASE WHEN fba_bs <> '720' THEN iznos END) AS saldo_ostalo
    FROM Arhiva
    WHERE matbroj IS NOT NULL AND partija IS NOT NULL AND konto IS NOT NULL
    GROUP BY matbroj, partija, konto, finrep_bs
    HAVING COUNT_BIG(*) = COUNT_BIG(fba_bs) AND COUNT_BIG(*) = COUNT_BIG(iznos)
),
Uzorci AS (
    SELECT
        *,
        ROW_NUMBER() OVER (PARTITION BY finrep_bs ORDER BY konto, partija, matbroj) AS redni_broj
    FROM PoPartiji
    WHERE saldo_720 = saldo_ostalo AND ROUND(saldo_ostalo, 2) <> 0
),
Nalazi AS (
    SELECT
        u.finrep_bs,
        CASE
            WHEN a.broj_knjizenja = 0 THEN N'Nema knjiženja za isti ključ'
            WHEN ROUND(a.saldo_analitika, 2) = ROUND(u.saldo_ostalo, 2) THEN N'Poklapa se sa saldom bez 720'
            WHEN ROUND(a.saldo_analitika, 2) = ROUND(2 * u.saldo_ostalo, 2) THEN N'Poklapa se sa zbirom obje klasifikacije'
            ELSE N'Razlikuje se od oba iznosa'
        END AS nalaz
    FROM Uzorci AS u
    CROSS APPLY (
        SELECT
            COUNT_BIG(*) AS broj_knjizenja,
            SUM(COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0)) AS saldo_analitika
        FROM dbo.analitika AS a
        WHERE a.partija = u.partija
          AND a.konto = u.konto
          AND (a.matbroj = u.matbroj OR a.jmbg = u.matbroj)
          AND a.datum_val < DATEADD(day, 1, @DatumIzvjestaja)
    ) AS a
    WHERE u.redni_broj <= 3
)
SELECT
    @DatumIzvjestaja AS datum_presjeka,
    p.finrep_bs,
    COALESCE(n.nalaz, N'Nema odgovarajućeg uzorka') AS nalaz,
    COUNT_BIG(n.finrep_bs) AS broj_uzoraka
FROM Pozicije AS p
LEFT JOIN Nalazi AS n ON n.finrep_bs = p.finrep_bs
GROUP BY p.finrep_bs, n.nalaz
ORDER BY p.finrep_bs, nalaz;

SET LOCK_TIMEOUT -1;
