-- Provjera razlike za FinRep poziciju 4010105 na ista tri dnevna uzorka.
-- Poredi predznak i salda zaključno s 01.12, 02.12. i 03.12.2026.
-- Prikazuje uslove koji se poklapaju, bez partija i pojedinačnih iznosa.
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
        TRIM(s.partija) AS partija,
        NULLIF(TRIM(s.matbroj), '') AS matbroj,
        NULLIF(TRIM(s.jmbg), '') AS jmbg,
        -SUM(s.sdin) AS saldo_dnevno
    FROM dbo.analstanja AS s
    JOIN Konta AS k ON k.konto = s.konto
    WHERE s.datumP >= @DatumPresjeka
      AND s.datumP < DATEADD(day, 1, @DatumPresjeka)
      AND NULLIF(TRIM(s.partija), '') IS NOT NULL
      AND COALESCE(NULLIF(TRIM(s.matbroj), ''), NULLIF(TRIM(s.jmbg), '')) IS NOT NULL
    GROUP BY k.finrep_bs, s.konto, TRIM(s.partija),
             NULLIF(TRIM(s.matbroj), ''), NULLIF(TRIM(s.jmbg), '')
    HAVING ROUND(SUM(s.sdin), 2) <> 0
),
Uzorci AS (
    SELECT *,
        ROW_NUMBER() OVER (PARTITION BY finrep_bs ORDER BY konto, partija, matbroj, jmbg) AS redni_broj
    FROM Dnevno
),
Salda AS (
    SELECT
        ROUND(u.saldo_dnevno, 2) AS dnevno,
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
    COUNT_BIG(*) AS broj_uzoraka,
    COUNT_BIG(CASE WHEN broj_knjizenja = 0 THEN 1 END) AS bez_knjizenja_do_datuma_izvjestaja,
    COUNT_BIG(CASE WHEN dnevno = izvjestajni THEN 1 END) AS isti_saldo_02_12,
    COUNT_BIG(CASE WHEN dnevno = -izvjestajni THEN 1 END) AS obrnut_predznak_02_12,
    COUNT_BIG(CASE WHEN dnevno = prethodni THEN 1 END) AS isti_saldo_01_12,
    COUNT_BIG(CASE WHEN dnevno = naredni THEN 1 END) AS isti_saldo_03_12,
    COUNT_BIG(CASE WHEN dnevno = 2 * izvjestajni THEN 1 END) AS dnevno_dvostruko_od_historije,
    COUNT_BIG(CASE WHEN izvjestajni = 2 * dnevno THEN 1 END) AS historija_dvostruko_od_dnevnog
FROM Salda;

SET LOCK_TIMEOUT -1;
