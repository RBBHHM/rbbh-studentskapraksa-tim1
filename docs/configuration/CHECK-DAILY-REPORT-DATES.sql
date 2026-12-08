-- Pokrenuti na DataHubu. Vraća samo datume i oznaku iz kalendara.
SET LOCK_TIMEOUT 5000;

DECLARE @Today date = CONVERT(date, SYSUTCDATETIME());
DECLARE @LastReportingDay date =
(
    SELECT MAX(CONVERT(date, Datum))
    FROM glava.dbo.RBBH_Kalendar
    WHERE Izvjestavanje = 1 AND Datum >= '20000101' AND Datum < @Today
);

SELECT @Today AS danas_utc, @LastReportingDay AS zadnji_izvjestajni_dan,
       DATEADD(day, 1, @LastReportingDay) AS ocekivani_datum_presjeka;

SELECT CONVERT(date, Datum) AS dan, Izvjestavanje
FROM glava.dbo.RBBH_Kalendar
WHERE Datum >= DATEADD(day, -7, @Today) AND Datum < DATEADD(day, 1, @Today)
ORDER BY Datum;

-- Provjerava očekivani presjek i novije presjeke iz zadnje sedmice.
SELECT datumP AS vrijeme_presjeka
FROM glava.dbo.analstanja
WHERE (datumP >= DATEADD(day, -7, @Today) AND datumP < DATEADD(day, 1, @Today))
   OR (datumP >= DATEADD(day, 1, @LastReportingDay) AND datumP < DATEADD(day, 2, @LastReportingDay))
GROUP BY datumP
ORDER BY datumP DESC;
