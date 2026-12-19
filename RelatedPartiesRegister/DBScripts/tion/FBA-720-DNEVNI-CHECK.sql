-- Upoređuje dnevni presjek i historijsku analitiku za VB_Ukupno.
-- Datumi su iz potvrđenog dnevnog uzorka: presjek 03.12. za stanje 02.12.
-- Ako taj presjek više nije u analstanja, rezultat to označava brojem 0.
USE glava;
SET LOCK_TIMEOUT 5000;

DECLARE @DatumIzvjestaja date = '20261202';
DECLARE @DatumPresjeka date = '20261203';

;WITH Pozicije AS (
    SELECT finrep_bs
    FROM (VALUES
        ('4010100'), ('4010101'), ('4010102'), ('4010103'),
        ('4010104'), ('4010105'), ('4010106'), ('4010109')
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
Nalazi AS (
    SELECT
        u.finrep_bs,
        CASE
            WHEN h.broj_knjizenja = 0 THEN N'Nema knjiženja za isti ključ'
            WHEN ROUND(u.saldo_dnevno, 2) = ROUND(h.saldo_historija, 2) THEN N'Poklapa se s historijom'
            ELSE N'Razlikuje se od historije'
        END AS nalaz
    FROM Uzorci AS u
    CROSS APPLY (
        SELECT
            COUNT_BIG(*) AS broj_knjizenja,
            SUM(COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0)) AS saldo_historija
        FROM dbo.analitika AS a
        WHERE a.konto = u.konto
          AND a.partija = u.partija
          AND (a.matbroj = u.matbroj OR a.jmbg = u.jmbg)
          AND a.datum_val < DATEADD(day, 1, @DatumIzvjestaja)
    ) AS h
    WHERE u.redni_broj <= 3
)
SELECT
    @DatumIzvjestaja AS datum_izvjestaja,
    @DatumPresjeka AS datum_presjeka,
    p.finrep_bs,
    COALESCE(n.nalaz, N'Nema odgovarajućeg uzorka na ovom dnevnom presjeku') AS nalaz,
    COUNT_BIG(n.finrep_bs) AS broj_uzoraka
FROM Pozicije AS p
LEFT JOIN Nalazi AS n ON n.finrep_bs = p.finrep_bs
GROUP BY p.finrep_bs, n.nalaz
ORDER BY p.finrep_bs, nalaz;

SET LOCK_TIMEOUT -1;
