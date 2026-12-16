-- Pokrenuti na DataHubu. Vraća samo datume i oznaku iz kalendara.
SET LOCK_TIMEOUT 5000;

DECLARE @Today date = CONVERT(date, SYSUTCDATETIME());
DECLARE @CanRun bit = CASE WHEN EXISTS
(
    SELECT 1
    FROM glava.dbo.RBBH_Kalendar
    WHERE Izvjestavanje = 1 AND Datum >= @Today AND Datum < DATEADD(day, 1, @Today)
) THEN 1 ELSE 0 END;

SELECT @Today AS dan_obrade_utc, @CanRun AS izvjestavanje_danas,
       CASE WHEN @CanRun = 1 THEN DATEADD(day, -1, @Today) END AS izvjestajni_dan,
       CASE WHEN @CanRun = 1 THEN @Today END AS ocekivani_datum_presjeka;

SELECT CONVERT(date, Datum) AS dan, Izvjestavanje
FROM glava.dbo.RBBH_Kalendar
WHERE Datum >= DATEADD(day, -7, @Today) AND Datum < DATEADD(day, 1, @Today)
ORDER BY Datum;

-- Provjerava današnji presjek i raspoložive presjeke iz zadnje sedmice.
SELECT datumP AS vrijeme_presjeka
FROM glava.dbo.analstanja
WHERE datumP >= DATEADD(day, -7, @Today) AND datumP < DATEADD(day, 1, @Today)
GROUP BY datumP
ORDER BY datumP DESC;
