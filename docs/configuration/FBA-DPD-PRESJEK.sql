-- Pokrivenost mjesečnih datuma u DPD izvoru i višestruke vrijednosti.
-- Svi rezultati su zbirni ili sadrže samo metapodatke.
SET LOCK_TIMEOUT 5000;

;WITH PoPartiji AS (
    SELECT
        CAST(Datum AS date) AS datum_presjeka,
        Matbroj,
        Partija,
        COUNT_BIG(*) AS broj_redova,
        MIN(Dani) AS min_dani,
        MAX(Dani) AS max_dani,
        MIN(DaniPrag) AS min_dani_prag,
        MAX(DaniPrag) AS max_dani_prag
    FROM defaults.dbo.KasnjenjaPL_Dnevna
    WHERE (Datum >= '20260929' AND Datum < '20261003')
       OR (Datum >= '20261029' AND Datum < '20261103')
       OR (Datum >= '20261202' AND Datum < '20261204')
    GROUP BY CAST(Datum AS date), Matbroj, Partija
),
PoKlijentu AS (
    SELECT
        datum_presjeka,
        Matbroj,
        COUNT_BIG(*) AS broj_partija,
        SUM(broj_redova) AS broj_redova,
        MIN(min_dani) AS min_dani,
        MAX(max_dani) AS max_dani,
        MIN(min_dani_prag) AS min_dani_prag,
        MAX(max_dani_prag) AS max_dani_prag,
        SUM(CAST(CASE WHEN min_dani <> max_dani OR min_dani_prag <> max_dani_prag THEN 1 ELSE 0 END AS bigint)) AS partije_s_vise_vrijednosti
    FROM PoPartiji
    GROUP BY datum_presjeka, Matbroj
)
SELECT
    datum_presjeka,
    COUNT_BIG(*) AS broj_klijenata,
    SUM(broj_redova) AS broj_redova,
    SUM(broj_partija) AS broj_partija,
    SUM(partije_s_vise_vrijednosti) AS partije_s_vise_vrijednosti,
    COUNT_BIG(CASE WHEN min_dani <> max_dani THEN 1 END) AS klijenti_s_razlicitim_Dani,
    COUNT_BIG(CASE WHEN min_dani_prag <> max_dani_prag THEN 1 END) AS klijenti_s_razlicitim_DaniPrag,
    COUNT_BIG(CASE WHEN max_dani IS NULL THEN 1 END) AS klijenti_bez_Dani,
    COUNT_BIG(CASE WHEN max_dani_prag IS NULL THEN 1 END) AS klijenti_bez_DaniPrag
FROM PoKlijentu
GROUP BY datum_presjeka
ORDER BY datum_presjeka;

-- BankReference aplikacije koristi bazu kod. Traže se kandidati za vezu,
-- bez čitanja podataka iz tih objekata.
IF HAS_DBACCESS(N'kod') = 1
BEGIN
    EXEC sys.sp_executesql N'
        ;WITH Kolone AS (
            SELECT s.name AS shema, o.name AS objekat, c.name AS kolona, c.column_id,
                   UPPER(REPLACE(c.name, ''_'', '''')) AS normalizovano
            FROM kod.sys.objects AS o
            JOIN kod.sys.schemas AS s ON s.schema_id = o.schema_id
            JOIN kod.sys.columns AS c ON c.object_id = o.object_id
            WHERE o.type IN (''U'', ''V'')
        )
        SELECT shema, objekat,
            STRING_AGG(CONVERT(nvarchar(max), kolona), N'', '') WITHIN GROUP (ORDER BY column_id) AS kolone_za_vezu
        FROM Kolone
        WHERE normalizovano LIKE ''%FBA%''
           OR normalizovano IN (''MATBROJ'', ''MATICNIBROJ'', ''JMBG'', ''PARTIJA'')
        GROUP BY shema, objekat
        HAVING MAX(CASE WHEN normalizovano LIKE ''%FBA%'' THEN 1 ELSE 0 END) = 1
           AND MAX(CASE WHEN normalizovano IN (''MATBROJ'', ''MATICNIBROJ'', ''JMBG'', ''PARTIJA'')
                        THEN 1 ELSE 0 END) = 1
        ORDER BY shema, objekat;';
END
ELSE
    SELECT N'kod' AS baza, HAS_DBACCESS(N'kod') AS ima_pristup;

SET LOCK_TIMEOUT -1;
