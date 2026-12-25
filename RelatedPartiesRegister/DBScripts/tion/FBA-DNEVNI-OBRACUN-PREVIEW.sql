-- Prototip internog dnevnog obračuna po partiji.
-- Zadani način sam bira do tri pravna lica s testiranog dnevnog presjeka
-- i prikazuje zbir bez identifikatora. Presjek služi samo za izbor uzorka.
USE glava;
SET LOCK_TIMEOUT 5000;

DECLARE @DatumIzvjestaja date = '20261202';
DECLARE @DatumUzoraka date = '20261203';

DECLARE @Klijenti TABLE (tip varchar(2), kljuc varchar(50), PRIMARY KEY (tip, kljuc));

INSERT INTO @Klijenti (tip, kljuc)
SELECT TOP (3) 'PL', TRIM(s.matbroj)
FROM dbo.analstanja AS s
WHERE s.datumP >= @DatumUzoraka
  AND s.datumP < DATEADD(day, 1, @DatumUzoraka)
  AND NULLIF(TRIM(s.matbroj), '') IS NOT NULL
  AND s.sdin <> 0
  AND EXISTS (
      SELECT 1 FROM dbo.kontplan AS k
      WHERE k.konto = s.konto AND k.Finrep_BS = '4010105'
  )
GROUP BY TRIM(s.matbroj)
ORDER BY TRIM(s.matbroj);

;WITH Pozicije AS (
    -- Dvije komponente iz odobrenog mjesečnog mapiranja.
    -- Primjena istih FinRep pozicija na dnevnu analitiku je predmet provjere.
    SELECT finrep_bs, komponenta
    FROM (VALUES
        ('1020100', 'BS'), ('1020101', 'BS'), ('1020102', 'BS'), ('1020108', 'BS'),
        ('1020105', 'BS'), ('1020104', 'BS'), ('1020106', 'BS'), ('1020110', 'BS'),
        ('1020204', 'BS'), ('1010100', 'BS'), ('1010200', 'BS'), ('1010202', 'BS'),
        ('1010204', 'BS'), ('1010300', 'BS'), ('1010400', 'BS'), ('1030100', 'BS'),
        ('1030101', 'BS'), ('1010206', 'BS'), ('1010302', 'BS'), ('1020200', 'BS'),
        ('1020201', 'BS'), ('1020300', 'BS'), ('1030200', 'BS'), ('1020202', 'BS'),
        ('1020400', 'BS'), ('1120100', 'BS'), ('1120102', 'BS'), ('4010100', 'VB'),
        ('4010101', 'VB'), ('4010102', 'VB'), ('4010104', 'VB'), ('4010109', 'VB'),
        ('4010103', 'VB'), ('4010105', 'VB'), ('4010106', 'VB')
    ) AS p(finrep_bs, komponenta)
),
Konta AS (
    -- Jedan red po kontu. Konto s različitim mapiranjima se prijavljuje.
    SELECT
        k.konto,
        MIN(p.komponenta) AS komponenta,
        COUNT(DISTINCT NULLIF(TRIM(k.Finrep_BS), ''))
          + MAX(CASE WHEN NULLIF(TRIM(k.Finrep_BS), '') IS NULL THEN 1 ELSE 0 END) AS broj_mapiranja
    FROM dbo.kontplan AS k
    LEFT JOIN Pozicije AS p ON p.finrep_bs = k.Finrep_BS
    GROUP BY k.konto
    HAVING COUNT(p.finrep_bs) > 0
),
Knjizenja AS (
    SELECT c.tip, c.kljuc, a.partija, a.konto, a.dindug, a.dinpot
    FROM @Klijenti AS c
    JOIN dbo.analitika AS a ON a.matbroj = c.kljuc
    WHERE c.tip = 'PL' AND a.datum_val < DATEADD(day, 1, @DatumIzvjestaja)

    UNION ALL

    SELECT c.tip, c.kljuc, a.partija, a.konto, a.dindug, a.dinpot
    FROM @Klijenti AS c
    JOIN dbo.analitika AS a ON a.jmbg = c.kljuc
    WHERE c.tip = 'FL' AND a.datum_val < DATEADD(day, 1, @DatumIzvjestaja)
),
PoPartiji AS (
    SELECT
        a.tip, a.kljuc, NULLIF(TRIM(a.partija), '') AS partija,
        SUM(CASE WHEN k.broj_mapiranja = 1 AND k.komponenta = 'BS'
                 THEN COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0) ELSE 0 END) AS bilans,
        SUM(CASE WHEN k.broj_mapiranja = 1 AND k.komponenta = 'VB'
                 THEN COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0) ELSE 0 END) AS vanbilans,
        COUNT_BIG(CASE WHEN k.broj_mapiranja > 1 THEN 1 END) AS nejasna_knjizenja
    FROM Knjizenja AS a
    JOIN Konta AS k ON k.konto = a.konto
    GROUP BY a.tip, a.kljuc, NULLIF(TRIM(a.partija), '')
)
SELECT
    @DatumIzvjestaja AS datum_izvjestaja,
    (SELECT COUNT_BIG(*) FROM @Klijenti) AS odabrani_klijenti,
    COUNT_BIG(partija) AS broj_partija,
    COUNT_BIG(CASE WHEN partija IS NULL THEN 1 END) AS grupe_bez_partije,
    COALESCE(SUM(nejasna_knjizenja), 0) AS knjizenja_s_nejasnim_kontom,
    SUM(CASE WHEN partija IS NOT NULL THEN bilans END) AS testni_zbir_bilansa,
    SUM(CASE WHEN partija IS NOT NULL THEN vanbilans END) AS testni_zbir_vanbilansa
FROM PoPartiji;

SET LOCK_TIMEOUT -1;
