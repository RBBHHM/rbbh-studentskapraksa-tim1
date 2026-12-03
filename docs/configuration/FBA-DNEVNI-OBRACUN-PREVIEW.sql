-- Prototip internog dnevnog obračuna po partiji.
-- Zadani način sam bira do tri pravna lica s testiranog dnevnog presjeka
-- i prikazuje zbir bez identifikatora. Presjek služi samo za izbor uzorka.
-- Za provjeru odabranih klijenata može se unijeti njihova lista kao JSON.
-- Tip PL koristi analitika.matbroj, a FL koristi analitika.jmbg.
-- Primjer strukture: [{"tip":"PL","kljuc":"0000000"},{"tip":"FL","kljuc":"0000000000000"}]
USE glava;
SET LOCK_TIMEOUT 5000;

DECLARE @DatumIzvjestaja date = '20261202';
DECLARE @DatumUzoraka date = '20261203';
DECLARE @KlijentiJson nvarchar(max) = NULL;

IF @KlijentiJson IS NOT NULL AND (ISJSON(@KlijentiJson) <> 1 OR LEFT(LTRIM(@KlijentiJson), 1) <> '[')
    THROW 50001, 'Lista klijenata mora biti ispravan JSON.', 1;

DECLARE @Klijenti TABLE (tip varchar(2), kljuc varchar(50), PRIMARY KEY (tip, kljuc));

IF @KlijentiJson IS NULL
BEGIN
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
END
ELSE
BEGIN
    IF EXISTS (
        SELECT 1 FROM OPENJSON(@KlijentiJson)
        WITH (tip nvarchar(100) '$.tip', kljuc nvarchar(4000) '$.kljuc')
        WHERE tip IS NULL OR tip NOT IN ('PL', 'FL') OR kljuc IS NULL
           OR LEN(TRIM(kljuc)) NOT BETWEEN 1 AND 50 OR TRIM(kljuc) LIKE '%[^0-9]%'
    )
        THROW 50002, 'Svaki klijent mora imati tip PL ili FL i numerički ključ u navodnicima.', 1;

    INSERT INTO @Klijenti (tip, kljuc)
    SELECT DISTINCT tip, TRIM(kljuc)
    FROM OPENJSON(@KlijentiJson)
    WITH (tip nvarchar(100) '$.tip', kljuc nvarchar(4000) '$.kljuc');
END;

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
),
Rezultat AS (
    SELECT p.partija, p.bilans, p.vanbilans, p.nejasna_knjizenja
    FROM PoPartiji AS p
)
SELECT
    @DatumIzvjestaja AS datum_izvjestaja,
    COUNT_BIG(*) AS odabrani_klijenti,
    (SELECT COUNT_BIG(*) FROM Rezultat WHERE partija IS NOT NULL) AS broj_partija,
    (SELECT COUNT_BIG(*) FROM Rezultat WHERE partija IS NULL) AS grupe_bez_partije,
    (SELECT COALESCE(SUM(nejasna_knjizenja), 0) FROM Rezultat) AS knjizenja_s_nejasnim_kontom,
    (SELECT SUM(bilans) FROM Rezultat WHERE partija IS NOT NULL) AS testni_zbir_bilansa,
    (SELECT SUM(vanbilans) FROM Rezultat WHERE partija IS NOT NULL) AS testni_zbir_vanbilansa
FROM @Klijenti;

SET LOCK_TIMEOUT -1;
