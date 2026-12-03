-- Provjera WCV-a na jednom mjesečnom presjeku.
-- U potvrđenom izvještaju traži isti datum, matični broj i partiju.
-- Predložak FBA s iznosom UIKR po klijentu nije referenca za WCV po partiji.
DECLARE @DatumPresjeka date = '20261130';

;WITH StanjePoPartiji AS (
    SELECT
        matbroj,
        partija,
        COUNT_BIG(*) AS broj_redova,
        COUNT(DISTINCT WCV_Hfx) AS broj_razlicitih_wcv,
        SUM(COALESCE(WCV_Hfx, 0)) AS wcv_samo_hfx,
        SUM(COALESCE(WCV_Hfx_okvir, 0)) AS dodatak_okvira
    FROM glava.dbo.alokacijaKolaterala_M
    WHERE Datum_izvjestaja >= @DatumPresjeka
      AND Datum_izvjestaja < DATEADD(day, 1, @DatumPresjeka)
      AND NULLIF(TRIM(matbroj), '') IS NOT NULL
      AND NULLIF(TRIM(partija), '') IS NOT NULL
    GROUP BY matbroj, partija
),
Sazetak AS (
    SELECT
        COUNT_BIG(*) AS ukupan_broj_partija,
        COUNT_BIG(CASE WHEN broj_redova > 1 THEN 1 END) AS partije_s_vise_redova,
        COUNT_BIG(CASE WHEN dodatak_okvira <> 0 THEN 1 END) AS partije_gdje_se_formule_razlikuju
    FROM StanjePoPartiji
)
SELECT
    @DatumPresjeka AS datum_presjeka,
    s.ukupan_broj_partija,
    s.partije_s_vise_redova,
    s.partije_gdje_se_formule_razlikuju,
    u.matbroj,
    u.partija,
    u.broj_redova,
    u.wcv_samo_hfx,
    u.wcv_samo_hfx + u.dodatak_okvira AS wcv_s_okvirom,
    u.dodatak_okvira AS razlika_formula
FROM Sazetak AS s
OUTER APPLY (
    SELECT TOP (5) p.*
    FROM StanjePoPartiji AS p
    WHERE p.dodatak_okvira <> 0 OR p.broj_razlicitih_wcv > 1
    ORDER BY
        CASE WHEN p.dodatak_okvira <> 0 THEN 0 ELSE 1 END,
        p.broj_redova DESC,
        p.partija,
        p.matbroj
) AS u
ORDER BY
    CASE WHEN u.dodatak_okvira <> 0 THEN 0 ELSE 1 END,
    u.broj_redova DESC,
    u.partija,
    u.matbroj;
