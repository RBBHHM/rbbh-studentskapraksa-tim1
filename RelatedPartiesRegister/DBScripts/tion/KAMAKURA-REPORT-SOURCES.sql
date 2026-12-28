-- Pokrenuti prvo u bazi glava, a zatim u bazi Kamakura procedura ako je druga.
-- Čita samo metapodatke koje račun već može vidjeti.
SELECT DB_NAME() AS trenutna_baza;

SELECT SCHEMA_NAME(o.schema_id) AS shema,
       o.name AS objekat,
       o.type_desc AS tip_objekta,
       s.base_object_name AS odrediste_sinonima,
       c.column_id AS redni_broj,
       c.name AS kolona,
       TYPE_NAME(c.user_type_id) AS tip_kolone,
       c.is_nullable
FROM sys.objects AS o
LEFT JOIN sys.columns AS c ON c.object_id = o.object_id
LEFT JOIN sys.synonyms AS s ON s.object_id = o.object_id
WHERE o.type IN ('U', 'V', 'SN')
  AND (LOWER(o.name) LIKE 'analstanj%'
    OR LOWER(o.name) LIKE 'anal[_]promet%'
    OR LOWER(o.name) LIKE 'analpromet%'
    OR LOWER(s.base_object_name) LIKE '%analstanj%'
    OR LOWER(s.base_object_name) LIKE '%anal[_]promet%'
    OR LOWER(s.base_object_name) LIKE '%analpromet%')
ORDER BY shema, objekat, redni_broj;

-- Prikazuje kandidate po imenu ili po dostupnom tekstu procedure.
-- Poklapanje u tekstu može biti i u komentaru.
SELECT SCHEMA_NAME(p.schema_id) AS shema,
       p.name AS kandidat,
       CASE WHEN m.definition IS NULL THEN 0 ELSE 1 END AS definicija_vidljiva,
       CASE WHEN LOWER(m.definition) LIKE '%analstanj%' THEN 1 ELSE 0 END AS spominje_analstanje,
       CASE WHEN LOWER(m.definition) LIKE '%anal[_]promet%'
              OR LOWER(m.definition) LIKE '%analpromet%' THEN 1 ELSE 0 END AS spominje_anal_promet
FROM sys.procedures AS p
LEFT JOIN sys.sql_modules AS m ON m.object_id = p.object_id
WHERE LOWER(p.name) LIKE '%kamakura%'
   OR LOWER(m.definition) LIKE '%analstanj%'
   OR LOWER(m.definition) LIKE '%anal[_]promet%'
   OR LOWER(m.definition) LIKE '%analpromet%'
ORDER BY shema, kandidat;
