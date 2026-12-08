# Provjera izvora za FBA izvještaj

Opažanja su iz definicije `glava.dbo.prcIAS_Eksponiranost_FBA` prikazane u SSMS-u 8.12.2026. Provjera je čitala definiciju procedure. Poređenje rezultata obračuna na istom presjeku još nije izvedeno.

## Potvrđeno u proceduri

| Dio | Opažanje |
| --- | --- |
| Izbor izvora, redovi 75–83 | Za `@Vrsta = 'M'` koristi `glava.dbo.anal_promet` i `glava.dbo.komitent_z_m`. Druga grana koristi `glava.dbo.analstanja` i `glava.dbo.komitent`. |
| Pomoćni datum presjeka, red 88 | Mjesečna grana dodjeljuje `@DatumP` iz `anal_promet.DatumP` za `datum_val = @Datum`. Na prikazanom redu `TOP 1` nema `ORDER BY`. Ako postoji više vrijednosti `DatumP` za isti `datum_val`, treba utvrditi očekivani izbor. |
| Glavni obračun, prikazani redovi 145 i 207 | Saldo u prikazanim izrazima koristi `SUM(dindug - dinpot)`. Grana za pravna lica ima i poseban uslov koji može dati nulu. |
| Dospijeće i kašnjenje | Prikazani dio procedure čita `defaults.dbo.kasnjenjapl_dnevna` uz datum izvještaja te razlikuje vrste kašnjenja. Prikazan je i `MAX(DaniPrag)` po klijentu i datumu. |
| Zaseban obračun, redovi 560–587 | Mjesečna grana posebnog bloka koristi `datum_val <= @datum`. Taj uslov pripada prikazanom posebnom obračunu. Filter glavne grane utvrđuje se iz njenog dinamičkog SQL-a. |

## Šta treba potvrditi prije promjene izvora u Registru

- Pročitati cijeli uslov u redovima 91–96 i utvrditi kada procedura nastavlja, uključujući postupanje kad nema `@DatumP`.
- Iz dinamičkog SQL-a za pravna i fizička lica pročitati cijele klauzule `WHERE` i `GROUP BY` nakon `FROM @TabelaStanja`. Utvrditi da li glavni izračun za izabrani mjesec koristi samo jedan presjek ili zbir do tog datuma i kako se biraju konta.
- Potvrditi s vlasnikom izvještaja da li Registar treba preuzeti isti poslovni obračun. Uporediti postojeći FinRep rezultat iz `ReportService.Fba.cs` s poslovno potvrđenim FBA rezultatom za isti zatvoreni mjesec, uz zasebnu provjeru bilansa, vanbilansa i DPD-a.
- Za sljedeću provjeru koristiti [upit za čitanje definicija](KAMAKURA-REPORT-CALCULATION.sql). Ograničiti razmjenu na relevantne izraze i izostaviti identifikatore klijenata i posebne literale. Sama FBA procedura u prikazanom kodu sadrži izmjene izvještajnih podataka.

## Primjena u Registru

Dnevni izvještaj koristi `glava.dbo.analstanja` prema provjeri za izvještajni datum 2.12.2026. i presjek `datumP` od 3.12.2026. Obračun grupiše saldo po licu i partiji prema finansijskim kolonama V2 mapiranja. Za potvrdu pravila treba ponoviti poređenje i za izvještajni dan pred vikend ili praznik.

Interni mjesečni izvještaj i FBA Excel koriste FinRep presjek za kraj traženog mjeseca. U prikazanim kolonama `anal_promet` nema klasifikacije `FBA_BS` potrebne za izuzetak 720. Za potvrdu eventualnog prelaska na Kamakura obračun potreban je potpun izvor s mapiranjem klasifikacije i poređenje oba rezultata za isti zatvoreni mjesec. Prazna klasifikacija na vanbilansnoj FinRep stavci zaustavlja obračun umjesto da se takva stavka izgubi iz totala.
