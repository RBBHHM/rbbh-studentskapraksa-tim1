-- Test obračuna WCV po matičnom broju i partiji.
-- Ograničeni period služi za provjeru na DataHubu.
-- Partije bez presjeka u tom periodu nisu obuhvaćene ovim testom.
DECLARE @OdDatuma date = '20261101';
DECLARE @DatumIzvjestaja date = '20261202';

;WITH PoDanu AS (
    SELECT
        matbroj,
        partija,
        CAST(Datum_izvjestaja AS date) AS datum_presjeka,
        COUNT_BIG(*) AS broj_redova,
        COUNT_BIG(WCV_Hfx) AS popunjeni_wcv,
        SUM(COALESCE(WCV_Hfx, 0)) AS wcv
    FROM glava.dbo.alokacijaKolaterala_M
    WHERE Datum_izvjestaja >= @OdDatuma
      AND Datum_izvjestaja < DATEADD(day, 1, @DatumIzvjestaja)
      AND NULLIF(TRIM(matbroj), '') IS NOT NULL
      AND NULLIF(TRIM(partija), '') IS NOT NULL
    GROUP BY matbroj, partija, CAST(Datum_izvjestaja AS date)
),
Presjeci AS (
    SELECT
        datum_presjeka, broj_redova, popunjeni_wcv, wcv,
        ROW_NUMBER() OVER (
            PARTITION BY matbroj, partija
            ORDER BY datum_presjeka DESC
        ) AS redoslijed
    FROM PoDanu
)
SELECT
    @DatumIzvjestaja AS datum_izvjestaja,
    @OdDatuma AS pocetak_testnog_perioda,
    datum_presjeka,
    COUNT_BIG(*) AS broj_partija,
    COUNT_BIG(CASE WHEN broj_redova > 1 THEN 1 END) AS partije_s_vise_redova,
    COUNT_BIG(CASE WHEN popunjeni_wcv = 0 THEN 1 END) AS partije_bez_popunjenog_wcv,
    COUNT_BIG(CASE WHEN wcv = 0 THEN 1 END) AS partije_sa_wcv_nula,
    SUM(wcv) AS ukupni_wcv
FROM Presjeci
WHERE redoslijed = 1
GROUP BY datum_presjeka
ORDER BY datum_presjeka DESC;
