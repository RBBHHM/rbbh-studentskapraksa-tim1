-- Pokrenuti prvo u bazi glava, a zatim u bazi gdje se nalaze Kamakura procedure ako je druga.
-- Rezultat sadrži metapodatke i nazive zavisnosti. Ne čita redove klijenata.
SELECT DB_NAME() AS baza,
       SCHEMA_NAME(o.schema_id) AS shema,
       o.name AS objekat,
       o.type_desc AS tip_objekta,
       c.column_id AS redni_broj,
       c.name AS kolona,
       TYPE_NAME(c.user_type_id) AS tip_kolone,
       c.is_nullable
FROM sys.objects AS o
LEFT JOIN sys.columns AS c ON c.object_id = o.object_id
WHERE o.type IN ('U', 'V', 'SN')
  AND (LOWER(o.name) LIKE 'analstanj%' OR LOWER(o.name) LIKE 'anal[_]promet%')
ORDER BY shema, objekat, redni_broj;

SELECT DISTINCT DB_NAME() AS baza_procedure,
       SCHEMA_NAME(p.schema_id) AS shema_procedure,
       p.name AS procedura,
       d.referenced_database_name AS baza_izvora,
       d.referenced_schema_name AS shema_izvora,
       d.referenced_entity_name AS izvor
FROM sys.procedures AS p
JOIN sys.sql_expression_dependencies AS d ON d.referencing_id = p.object_id
WHERE LOWER(d.referenced_entity_name) LIKE 'analstanj%'
   OR LOWER(d.referenced_entity_name) LIKE 'anal[_]promet%'
ORDER BY shema_procedure, procedura, izvor;

-- Obuhvata i kandidata kod kojeg je naziv izvora unesen u dinamički SQL.
-- Poklapanje može biti u komentaru. Za pravilo datuma i mapiranje iznosa
-- treba pogledati relevantni FROM/JOIN, WHERE i izraz za saldo u proceduri.
SELECT DB_NAME() AS baza,
       SCHEMA_NAME(p.schema_id) AS shema,
       p.name AS kandidat
FROM sys.procedures AS p
JOIN sys.sql_modules AS m ON m.object_id = p.object_id
WHERE LOWER(m.definition) LIKE '%analstanj%'
   OR LOWER(m.definition) LIKE '%anal[_]promet%'
ORDER BY shema, kandidat;
