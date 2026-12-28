# Regulatorno izvještavanje — UAT konfiguracija i kriteriji prihvata

## Status i cilj
Regulatorni izvještaji moraju koristiti stvarne bankovne presjeke; lokalni limiti nisu rezervni finansijski izvor. Dostupnost objekata u Object Exploreru nije dokaz dostupnosti ili nedostupnosti SELECT-a pod identitetom aplikacije. Nije izvršena provjera na stvarnom FinRep serveru iz ovog repozitorija.

## Sljedivost zahtjeva
Pregledani su zahtjevi u `requirements/[Related Parties Register] Prepravke.docx` i Excel datoteke u `requirements/regulatorno izvjestavanje fajlovi`.

| Zahtjev / referenca | Grananje implementacije | Preostala verifikacija |
|---|---|---|
| Dnevni interni presjek | Kalendar Banke određuje dan obrade; izvještaj je za prethodni dan. Core/DailyHistory za tačan datum; postojeća analstanja grana samo uz odgovarajuću konfiguraciju. | Na dan označen za izvještavanje provjeriti stvarni datum i iznose. Neradni dan ne smije stvoriti izvještaj. |
| V2 ISPRAVNO (Sheet3) | 28 finansijskih komponenti/izvedenih iznosa; zbir po klijentu i partiji; bruto, IV i neto odvojeno. | Usporediti svaki iznos s potvrđenim Excelom za isti skup lica i datum; posebno kolonu ukupno bilans + VB. |
| MCH FINREP dorada FILTERI | Dinamički katalog Dimensions.FiltersCatalog + DimensionFilters, AliasDescription = Related Parties Register, eksplicitna veza naziva filtera i izlaznih kolona. | Potvrditi kompletan aktualni katalog; ne preći na stari hardkodirani set kako bi se prikrila greška mapiranja. |
| MCH / V2 razlike | MCH sadrži dodatne/izmijenjene šifre i preklapanje 1120101 i 1120103 između Investments i OtherNon-FinancialAsset. Obrada se zaustavlja ako preklapanje utiče na stvarne iznose. | Finansije moraju potvrditi konačnu klasifikaciju ovih šifri i usaglasiti revidirani katalog. |
| 30 09 2026 registar maticni brojevi / NRT usklađivanje | FBA UIKR = finansijska imovina bez ulaganja + ostala nefinansijska imovina + vanbilansne obaveze/limiti, uz isključenje FBA_BS 720; nije identičan bruto internom zbiru. | Validirati protiv referentnog septembarskog presjeka, sa istim registrom i klasifikacijama. |
| Mjesečni FBA predložak | Fiksni propisani izlaz, uključujući identifikaciju, osnov povezanosti, indikatore i UIKR; DPD iz defaults.dbo.KasnjenjaPL_Dnevna, Dani za FL / DaniPrag za PL. | Provjeriti šablon, sadržaj, null DPD, nerezidente i identifikatore; bez izmišljanja vrijednosti za nedostajući presjek. |
| Bez partije / bez WCV | Nedostajuća partija grupisana per lice, ne spaja različite klijente; WCV nije dio aktuelnog obračuna. | Provjeriti Excel i kontrolne zbirove. |
| Arhiva i preuzimanje | Snimljeni snapshot; preuzimanje ne regeneriše izvještaj. Porijeklo ostaje sačuvano u zapisu izvještaja, ne označava usaglašenost. | Ponovo preuzeti isti izvještaj nakon promjene izvora; uporediti sadržaj. |
| Pregled prekoračenja | Trenutni brojač čita postojeće BAM limite iz legacy exposure modela za PL s jednoznačnim ključem. | Potvrditi s Biznisom da je to željeni opseg; nula ne znači da su svi mogući limiti provjereni. |
| Obuhvat | Interni izvještaj prikazuje stvarno mapirana lica; nakon generisanja upozorava ako ih je manje od registra. | Provjeriti zašto nedostaju klijenti, te dogovoriti trajni prikaz obuhvata u historiji; postojeća arhiva ne vraća RegistryClients za stare zapise. |

## Konfiguracija
`appsettings.Development.json` uključuje tri postojeća prekidača za lokalni razvoj i UAT (na ovom projektu UAT ima ASPNETCORE_ENVIRONMENT=Development). Produkcijski zadani prekidači u appsettings.json ostaju isključeni dok se ne potvrdi usaglašenost i odobri aktiviranje. OCP eksplicitne environment varijable imaju prednost nad appsettings datotekama.

UAT Deployment / Environment, po potrebi postaviti ili provjeriti:
- `FinanceMonthly__Enabled=true`
- `FinanceMonthly__InternalByParty=true`
- `FinanceDaily__Enabled=true`

Postojeća konfiguracija već ima BAM, FinanceMonthly:CustomerKeyColumn=Maticni_broj, AmountColumn=saldo, FinrepCodeColumn=Finrep_Bs, FbaCodeColumn=FBA_BS, ArchiveSchema=MonthlyHistory, ArchiveTablePrefix=Bilans_Stanja_Mjesecni_, UseRegisterFilters=true, DailyCoreDateColumn=Datum, MonthlyCoreDateColumn=Datum, SingleCoreSnapshot=true, FinanceDaily:Database=glava.

Ako aplikacija ne koristi ispravan bankovni identitet, dodati/izmijeniti **samo u OCP Secretu** `FinanceMonthly__ConnectionString` prema odobrenom pristupu DataHub/FinRep (bez stvarnog passworda u kodu, tiketima ili logovima). Za ovo okruženje koristi se SQL username/password autentifikacija (Integrated Security=False), ne Kerberos. Finance builder zadržava izabrani auth, postavlja connect timeout 5 s, Encrypt=true i TrustServerCertificate=true; posljednje ne validira identitet servera. S DBA/InfoSec usaglasiti certifikat i sigurnosni exception; ne mijenjati TLS postavke bez odobrenja. Isti SQL identitet mora imati odobren SELECT i nad potrebnim glava/defaults objektima; ne dodjeljivati široke admin privilegije. Lokalno koristiti user secrets ako je potreban override. Po izmjeni varijabli/Secret-a rollout novog poda.

## Read-only provjera pod predviđenim runtime identitetom
Primjeri ne vraćaju podatke o pojedinačnim klijentima. Prilagoditi datum stvarno raspoloživom presjeku. SELECT TOP(0) provjerava pristup i vezivanje kolona, ne dokazuje da postoje redovi; SELECT TOP(1) 1 ili Datum provjerava prisustvo zapisa.

```sql
SELECT TOP (1) Datum FROM FinRep_db.Core.Bilans_Stanja_Mjesecni;
SELECT TOP (1) Datum FROM FinRep_db.Core.Bilans_Stanja_Dnevni;
SELECT TOP (0) Maticni_broj, Partija, saldo, Finrep_Bs, FBA_BS
FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20260930;
SELECT TOP (1) 1 FROM FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20260930;
SELECT DISTINCT c.FILTER_NAME
FROM FinRep_db.Dimensions.FiltersCatalog c
JOIN FinRep_db.Dimensions.DimensionFilters d ON d.Filter_Name = c.FILTER_NAME
WHERE c.AliasDescription = 'Related Parties Register';
SELECT TOP (10) Datum, Izvjestavanje FROM glava.dbo.RBBH_Kalendar
WHERE Datum >= CAST(GETDATE() AS date) AND Izvjestavanje = 1 ORDER BY Datum;
SELECT TOP (1) 1 FROM defaults.dbo.KasnjenjaPL_Dnevna
WHERE Datum >= '20260930' AND Datum < '20261001';
```

Periodi: katalog služi za historijski pregled. Ako nema čitljivih arhivskih objekata u katalogu, provjeravaju se direktnim SELECT-om tačni nazivi za posljednjih 12 završenih mjeseci. Stariji periodi bez vidljivog kataloga mogu se eksplicitno mapirati preko FinanceMonthly:MonthlyTables (npr. ključ 2026-09 i vrijednost MonthlyHistory.Bilans_Stanja_Mjesecni_20260930). Generisanje uvijek ponovo čita odabrani tačan presjek; SQL 208 za nepostojeći objekat nije isto što i 229 (zabranjen pristup). Nema proizvoljnog odabira najnovijeg datuma umjesto traženog.

## UAT testovi
1. Provjeriti da SQL identitet backenda može izvršiti navedene SELECT-e, ne samo interaktivni korisnik SSMS-a.
2. Osvježiti Regulatorno izvještavanje kao admin; dnevni, mjesečni i FBA su vidljivi; mjesečni/FBA su onemogućeni ako nema dostupnog perioda.
3. Odabrati 09/2026 ako je dostupan; generisati interni i FBA Excel. Usporediti s potvrđenim mapiranjem i FBA predloškom (isti klijenti, presjek, BAM i iznosi).
4. Dnevni izvještaj: testirati dozvoljen dan obrade, tačan presjek i nedostupan presjek. Provjeriti da se izvještaj ne sačuva kad stvarni podaci nedostaju.
5. Testirati FL i PL, vodeće nule, bez partije, prekoračenje jedinstvenog BAM limita i djelimični obuhvat. Ne smije biti dvostrukog brojanja.
6. Arhiva: provjeriti kolone, datum generisanja, ponovno preuzimanje bez duplikata, oba tipa sa paginacijom.
7. Testirati BS/EN/DE i svijetlu/tamnu temu, pristup običnog korisnika (bez generisanja) i korisnika sa potrebnim dozvolama.
8. Za grešku: u OCP logovima zabilježiti Phase/SqlNumber/TraceId, datum i tip izvještaja; bez tokena, identifikatora klijenata ili lozinki.

Prije PROD obavezno potvrditi finansijske iznose, pokrivenost izvještaja, konačnu klasifikaciju preklapajućih šifri, opseg brojača prekoračenja i stvarni runtime pristup. Nije potrebna nova DB struktura za ovu UI/config izmjenu.

## Lokalna dijagnostika performansi (20.12.2026)

- `finance.calendar_closed` (409) je očekivani rezultat ako bankarski kalendar ne predviđa dnevnu obradu. Nije greška konekcije niti se smije zaobići.
- `ExecuteFinanceQuery` / `ExecuteExposureQuery` kod sporog izvršenja (mjesečni SQL command timeout 90 s; portal InternalMonthlyReports 180 s; Reports 30 s): provjeriti stvarni execution plan i SQL wait/IO. Broj 0 sam po sebi ne dokazuje SQL timeout; broj -2 u bilo kojoj stavci SqlException.Errors prepoznaje se kao timeout.
- Mali skup klijenata koristi privremenu projekciju istog SQL tipa i kolacije kao Maticni_broj, sa normalizacijom razmaka na maloj strani JOIN-a. Metadata provjera traži upotrebljiv indeks s vodećim client key. Ako je dostupan i mali skup pogodan, koristi se native lookup; inače se preferira jedan scan s HASH JOIN. Bez odgovarajućeg indeksa veliki izvor još uvijek zahtijeva skeniranje. Ne uvode se novi trajni objekti.
- FBA prvo čita obavezni DPD. SQL 923 na `ReadDpdForRegistry` označava restricted mode baze; provjeriti `defaults` s DBA timom. Ne dodjeljivati sysadmin niti mijenjati režim baze iz aplikacije. Dok DPD nije dostupan, FBA se ne generiše.
- Ako i dalje sporo: DBA treba provjeriti postojeće indekse/statistike i blokade za tačan mjesečni Core/arhivski objekat. Kandidat za procjenu je indeks s vodećim Maticni_broj (odnosno Datum i Maticni_broj kod višestrukih presjeka), uz kolone potrebne za saldo, partiju i FinRep/FBA klasifikaciju. Ne kreirati ga automatski; DBA treba provjeriti tipove, veličinu, workload i plan. Za DPD provjeriti pristup i indeks date/client. Skripta `DBScripts/finrep-lookup-indexes.sql` vraća samo metadata i ne mijenja bazu.

## Status provjere 21.12.2026

Prema lokalnom testu korisnice (nije ponovljen iz repozitorija), mjesečni presjek 30.11.2026 generisan je s obuhvatom 1 od 3 lica; ne predstavlja finansijski sign-off. Dnevni je prvo odbijen zbog kalendara, a kasnije je glava bila RESTORING; defaults je bio ONLINE/RESTRICTED_USER bez pristupa i FBA DPD čitanje je odbijeno. DBA treba provjeriti raspoloživost i pristup pod runtime SQL identitetom. Ne mijenjati režime baza niti zaobilaziti kalendar. Ponoviti dnevni/FBA kada su izvori dostupni i izvršiti reconciliation prije PROD.
