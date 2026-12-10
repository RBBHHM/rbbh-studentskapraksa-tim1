-- Provjera FinRep pozicije 4010105 na najviše tri dnevna uzorka.
-- Vraća zbirne brojeve za izbor uzorka i poređenje s historijom.
-- Datumi se mogu postaviti na drugi potvrđeni par dana izvještaja i presjeka.
USE glava;
SET LOCK_TIMEOUT 5000;

DECLARE @DatumIzvjestaja date = '20261202';
DECLARE @DatumPresjeka date = '20261203';

;WITH Pozicije AS (
    SELECT finrep_bs
    FROM (VALUES
        ('4010105')
    ) AS v(finrep_bs)
),
Konta AS (
    SELECT DISTINCT k.konto, p.finrep_bs
    FROM dbo.kontplan AS k
    JOIN Pozicije AS p ON p.finrep_bs = k.Finrep_BS
),
Dnevno AS (
    SELECT
        k.finrep_bs,
        s.konto,
        NULLIF(TRIM(s.partija), '') AS partija,
        NULLIF(TRIM(s.matbroj), '') AS matbroj,
        NULLIF(TRIM(s.jmbg), '') AS jmbg,
        COUNT_BIG(*) AS broj_redova,
        -SUM(s.sdin) AS saldo_sdin,
        SUM(CONVERT(decimal(38,12), s.dindug - s.dinpot)) AS saldo_aplikacije,
        COUNT_BIG(CASE WHEN s.dindug IS NULL OR s.dinpot IS NULL THEN 1 END) AS redovi_bez_iznosa
    FROM dbo.analstanja AS s
    JOIN Konta AS k ON k.konto = s.konto
    WHERE s.datumP >= @DatumPresjeka
      AND s.datumP < DATEADD(day, 1, @DatumPresjeka)
    GROUP BY k.finrep_bs, s.konto, NULLIF(TRIM(s.partija), ''),
             NULLIF(TRIM(s.matbroj), ''), NULLIF(TRIM(s.jmbg), '')
),
Grupe AS (
    SELECT *,
        CASE WHEN partija IS NOT NULL AND COALESCE(matbroj, jmbg) IS NOT NULL THEN 1 ELSE 0 END AS potpun_kljuc
    FROM Dnevno
),
Dijagnostika AS (
    SELECT
        COALESCE(SUM(broj_redova), 0) AS redovi_pozicije_na_presjeku,
        COUNT_BIG(CASE WHEN potpun_kljuc = 1 THEN 1 END) AS grupe_s_potpunim_kljucem,
        COUNT_BIG(CASE WHEN potpun_kljuc = 1 AND ROUND(saldo_sdin, 2) <> 0 THEN 1 END) AS grupe_s_nenultim_sdin,
        COUNT_BIG(CASE WHEN potpun_kljuc = 1 AND ROUND(saldo_aplikacije, 2) <> 0 AND redovi_bez_iznosa = 0 THEN 1 END) AS grupe_s_nenultim_saldom_aplikacije,
        COUNT_BIG(CASE WHEN potpun_kljuc = 1 AND redovi_bez_iznosa > 0 THEN 1 END) AS grupe_s_nepotpunim_iznosima
    FROM Grupe
),
Uzorci AS (
    SELECT *,
        ROW_NUMBER() OVER (PARTITION BY finrep_bs ORDER BY konto, partija, matbroj, jmbg) AS redni_broj
    FROM Grupe
    WHERE potpun_kljuc = 1
      AND (ROUND(saldo_sdin, 2) <> 0 OR (ROUND(saldo_aplikacije, 2) <> 0 AND redovi_bez_iznosa = 0))
),
Salda AS (
    SELECT
        ROUND(u.saldo_sdin, 2) AS dnevno,
        CASE WHEN u.redovi_bez_iznosa = 0 THEN ROUND(u.saldo_aplikacije, 2) END AS saldo_aplikacije,
        h.broj_knjizenja,
        ROUND(h.saldo_prethodni_dan, 2) AS prethodni,
        ROUND(h.saldo_izvjestajni_dan, 2) AS izvjestajni,
        ROUND(h.saldo_naredni_dan, 2) AS naredni
    FROM Uzorci AS u
    CROSS APPLY (
        SELECT
            COUNT_BIG(CASE WHEN a.datum_val < DATEADD(day, 1, @DatumIzvjestaja) THEN 1 END) AS broj_knjizenja,
            SUM(CASE WHEN a.datum_val < @DatumIzvjestaja
                     THEN COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0) END) AS saldo_prethodni_dan,
            SUM(CASE WHEN a.datum_val < DATEADD(day, 1, @DatumIzvjestaja)
                     THEN COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0) END) AS saldo_izvjestajni_dan,
            SUM(COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0)) AS saldo_naredni_dan
        FROM dbo.analitika AS a
        WHERE a.konto = u.konto
          AND a.partija = u.partija
          AND (a.matbroj = u.matbroj OR a.jmbg = u.jmbg)
          AND a.datum_val < DATEADD(day, 2, @DatumIzvjestaja)
    ) AS h
    WHERE u.redni_broj <= 3
)
SELECT
    @DatumIzvjestaja AS datum_izvjestaja,
    @DatumPresjeka AS datum_presjeka,
    d.*,
    p.*
FROM Dijagnostika AS d
CROSS JOIN (
    SELECT
        COUNT_BIG(*) AS broj_uzoraka,
        COUNT_BIG(CASE WHEN broj_knjizenja > 0 AND saldo_aplikacije = izvjestajni THEN 1 END) AS saldo_aplikacije_isti_izvjestajni_dan,
        COUNT_BIG(CASE WHEN broj_knjizenja > 0 AND saldo_aplikacije = -izvjestajni THEN 1 END) AS saldo_aplikacije_obrnut_izvjestajni_dan,
        COUNT_BIG(CASE WHEN broj_knjizenja = 0 THEN 1 END) AS bez_knjizenja_do_datuma_izvjestaja,
        COUNT_BIG(CASE WHEN dnevno = izvjestajni THEN 1 END) AS isti_sdin_izvjestajni_dan,
        COUNT_BIG(CASE WHEN dnevno = -izvjestajni THEN 1 END) AS obrnut_sdin_izvjestajni_dan,
        COUNT_BIG(CASE WHEN dnevno = prethodni THEN 1 END) AS isti_sdin_prethodni_dan,
        COUNT_BIG(CASE WHEN dnevno = naredni THEN 1 END) AS isti_sdin_naredni_dan,
        COUNT_BIG(CASE WHEN dnevno = 2 * izvjestajni THEN 1 END) AS dnevno_dvostruko_od_historije,
        COUNT_BIG(CASE WHEN izvjestajni = 2 * dnevno THEN 1 END) AS historija_dvostruko_od_dnevnog
    FROM Salda
) AS p;

SET LOCK_TIMEOUT -1;
