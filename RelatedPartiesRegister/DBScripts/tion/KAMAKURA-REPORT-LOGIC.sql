-- Pokrenuti u bazi glava. Ponoviti u bazi kod samo ako treba dodatna referenca.
-- Čita samo metapodatke. Ne pokreće pronađene procedure i ne čita poslovne redove.
SELECT DB_NAME() AS trenutna_baza;

-- Osnovni objekti bez arhivskih varijanti kao što je anal_promet05.
SELECT SCHEMA_NAME(o.schema_id) AS shema,
       o.name AS objekat,
       o.type_desc AS tip_objekta,
       c.column_id AS redni_broj,
       c.name AS kolona,
       TYPE_NAME(c.user_type_id) AS tip_kolone,
       c.precision AS preciznost,
       c.scale AS decimale,
       c.is_nullable
FROM sys.objects AS o
LEFT JOIN sys.columns AS c ON c.object_id = o.object_id
WHERE o.type IN ('U', 'V', 'SN')
  AND LOWER(o.name) IN ('analstanje', 'analstanja', 'anal_promet', 'analpromet')
ORDER BY shema, objekat, redni_broj;

-- Kandidati po nazivu i tekstu. Poklapanje u komentaru ili nazivu arhivskog
-- objekta je moguće. Ovaj rezultat ne dokazuje da procedura gradi traženi izvještaj.
SELECT TOP (12)
       SCHEMA_NAME(p.schema_id) AS shema,
       p.name AS procedura,
       src.izvor,
       CASE WHEN LOWER(m.definition) LIKE '%sal[_]bam%' THEN 1 ELSE 0 END AS spominje_Sal_BAM,
       CASE WHEN LOWER(m.definition) LIKE '%dindug%' AND LOWER(m.definition) LIKE '%dinpot%'
            THEN 1 ELSE 0 END AS spominje_dug_i_pot,
       SUBSTRING(m.definition, CASE WHEN hit.pozicija > 100 THEN hit.pozicija - 100 ELSE 1 END, 900) AS isjecak_prve_reference
FROM sys.procedures AS p
JOIN sys.sql_modules AS m ON m.object_id = p.object_id
CROSS APPLY (VALUES ('analstanje', N'analstanj'),
                    ('anal_promet', N'anal_promet'),
                    ('anal_promet', N'analpromet')) AS src(izvor, trazeni_tekst)
CROSS APPLY (VALUES (CHARINDEX(src.trazeni_tekst, LOWER(m.definition)))) AS hit(pozicija)
WHERE hit.pozicija > 0
  AND (LOWER(p.name) LIKE '%kamakur%'
       OR LOWER(p.name) LIKE '%fba%'
       OR LOWER(p.name) LIKE '%povezan%'
       OR LOWER(p.name) LIKE '%registar%'
       OR LOWER(p.name) LIKE '%izlozen%'
       OR LOWER(p.name) LIKE '%izložen%'
       OR LOWER(m.definition) LIKE '%kamakur%')
ORDER BY CASE WHEN LOWER(p.name) LIKE '%kamakur%' THEN 0 ELSE 1 END,
         shema, procedura, src.izvor, hit.pozicija;
