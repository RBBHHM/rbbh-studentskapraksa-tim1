# Regulatorno izvještavanje u Registru povezanih lica

Status za Finansije, Risk i vlasnike izvora podataka · 11.12.2026.

## Šta je trenutno napravljeno

U Registru su implementirani dnevni i interni mjesečni Excel po licu i partiji te zaseban mjesečni FBA Excel s jednim redom po licu. Dnevni i mjesečni obračun koriste FinRep Core bilanse po datumu, uz mjesečnu arhivu za ranije periode, a FBA kombinuje FinRep izloženost, podatke o povezanim licima iz Registra i DPD iz izvora kašnjenja. Interni formati koriste raspored i obračunske kolone V2 mapiranja, uključujući bilans, vanbilans, ispravke vrijednosti, bruto i neto iznose. Šifre za iznose čitaju se iz FinRep kataloga za Registar. WCV je privremeno izostavljen. Implementirani su izbor dostupnih mjeseci, provjere dozvola, poruke za nekompletan ili nedostupan izvor, arhiviranje obračuna s datumom, izvorom i autorom, ponovni download iz sačuvanog presjeka te zaseban izvoz pravnih lica s limitima. Poslovna potvrda iznosa i kompletnosti na stvarnim presjecima i dalje je otvorena.

## Šta još treba potvrditi ili riješiti

### 1. Pristup DataHubu iz backenda

Zahtjev za pristup je poslan. Potrebno je potvrditi da račun pod kojim se backend stvarno izvršava može otvoriti konekciju i čitati izvore. Razvojna konfiguracija izvora koristi Windows autentikaciju. Uspješan SSMS upit pod korisničkim računom potvrđuje samo pristup tog računa. Za lokalno i ciljno okruženje treba evidentirati koja se identifikacija stvarno koristi i koji je rezultat za svaki izvor.

| Korak | Potreban pristup za čitanje |
| --- | --- |
| Dnevni datum i iznosi | `glava.dbo.RBBH_Kalendar`, `glava.dbo.analstanja`, `glava.dbo.kontplan` |
| FinRep šifrarnici i bilansi | `FinRep_db.Dimensions.FiltersCatalog`, `DimensionFilters`, `FinRep_db.Core.Bilans_Stanja_Dnevni` i `Bilans_Stanja_Mjesecni` |
| Odabir mjeseca i mjesečni iznosi | Vidljivost i čitanje relevantnih tabela FinRep arhive, npr. `FinRep_db.MonthlyHistory.Bilans_Stanja_Mjesecni_20260930` |
| FBA kašnjenje | `defaults.dbo.KasnjenjaPL_Dnevna` |
| Referentni obračun | Poslovno potvrđen izlaz za isti period i uzorak te, ako treba razjasniti razliku, odgovarajući dijelovi definicije postojeće procedure |

U prethodnim logovima pregled mjesečne arhive padao je pri otvaranju konekcije ili čitanju kataloga, zavisno od pokušaja. Kad se pristup potvrdi, treba odvojeno provjeriti otvaranje konekcije, listu mjeseci i čitanje konkretne mjesečne tabele. SQL greška `229` za `StageUserLifecycleNotices` odnosi se na notifikacije u bazi Registra. Provjera te procedure ne potvrđuje pristup finansijskim izvorima.

[Konfiguracija i dijagnostika](ENVIRONMENT-VARIABLES.md)

### 2. Dnevni datum i izbor presjeka

Trenutni kod koristi današnji UTC datum kao dan obrade. Ako je taj dan u `RBBH_Kalendar` označen sa `Izvjestavanje = 1`, datum izvještaja je prethodni kalendarski dan. U `Core.Bilans_Stanja_Dnevni` traži se `Datum` za izvještajni dan. Potvrditi odgovara li vrijednost stvarno stanju prethodnog dana. Datum izvještaja zatim određuje koji zapisi Registra važe.

U ranijem primjeru za `analstanja` dan obrade je **8.12.2026.**, datum izvještaja **7.12.2026.**, a presjek nosi datum **8.12.2026.** Treba potvrditi koji je očekivani par datuma prvog dana obrade poslije vikenda, praznika ili prekida obrade. Ako za dan postoji više vremena presjeka, treba potvrditi pravilo za izbor objavljenog presjeka. Kod trenutno zaustavlja obračun kad nema presjeka ili kad ima više kandidata.

Naknadna SSMS provjera 10.12.2026. pokazala je `Izvjestavanje = NULL` u kalendarskom redu, pa provjera vraća `izvjestavanje_danas = 0` i prazne datume izvještaja i očekivanog presjeka. U `analstanja` je vidljiv presjek `10.12.2026. 00:00:00`. Današnje zaustavljanje po trenutnom pravilu objašnjava kalendar iako presjek postoji. U pregledanom rasponu od 3. do 10.12. jedino 8.12. ima oznaku `1`. Vlasnik kalendara treba potvrditi značenje `NULL` i šta se očekuje kada je presjek dostupan, a kalendarska oznaka nije postavljena.

[Upit za provjeru kalendara i presjeka](CHECK-DAILY-REPORT-DATES.sql)

### 3. Dnevno mapiranje i kontrola vanbilansa

Dostavljeni SQL spaja `Finrep_BS` sa `Leaf_Value` za alias `Related Parties Register` i sabira `saldo` po opisu. Aplikacija koristi šifrarnik po komponentama i zadržava razradu po licu i partiji. Zbir cijele banke po opisu nije kontrolni zbir za lica iz Registra. [Provjera](FINREP-REGISTAR-PROVJERA.sql) vraća šifre i kolone oba Core bilansa. Obje Core tabele imaju Datum (varchar), Partija, Maticni_broj, Finrep_Bs, FBA_BS i Saldo. Kod koristi Saldo i izuzima 720 u vanbilansnim komponentama. Potrebna je provjera prema stvarnom presjeku.

**Otvoreno za Finansije.** List mapping i SQL daju šifre 1120101 i 1120103 i za Investments (O) i za OtherNon-FinancialAsset (P). Kojoj koloni pripada svaka šifra i treba li ući u FBA izloženost? Do potvrde, nenulta stavka obuhvaćenog lica u obje grupe zaustavlja generisanje prije snimanja. Šifra 1110100 prati novi filter OtherNon-FinancialAsset. SQL za CashAndMR sadrži i 1010207, koje nema u dostavljenom listu mapping. U Excelu je V za neiskorištene limite i W za potencijalne obaveze.

#### Ranije provjere za analstanja (samo kada je dnevni Core isključen)

Dnevni iznos polazi od `dindug - dinpot` iz `analstanja`, spoja na konto i mapiranja na `Finrep_BS`. Grupisanje izlaza je po vrsti lica, finansijskom ključu i partiji. Treba potvrditi da se izbor konta, predznak i uključeni redovi poklapaju s kontrolnim obračunom. Za FinRep poziciju `4010105`, koja ulazi u neiskorištene limite, već postoji dijagnostika za poređenje predznaka i kriterija datuma na uzorcima od 1. do 3.12.2026. Treba evidentirati rezultat poređenja i pravilo koje zatvara razliku.

Mjesečni FinRep ima klasifikaciju `FBA_BS` i koristi izuzetak `720` u relevantnim vanbilansnim grupama. Raniji obračun iz analstanja ne primjenjuje taj izuzetak. Ako treba da se primijeni i dnevno, potrebno je potvrditi izvor iz kojeg se oznaka može pouzdano dobiti po odgovarajućoj stavci i datum važenja te veze. Podudarnost samog broja šifre između dvije klasifikacije nije dovoljna za zaključak da je riječ o istoj stavci.

SSMS provjera za izvještajni datum 2.12.2026. i datum presjeka 3.12.2026. vratila je `broj_uzoraka = 0`. Izvorni upit u uzorak je uključivao samo grupe s identifikatorom, partijom i iznosom `SUM(sdin)` različitim od nule nakon zaokruživanja na dvije decimale. Nule u kolonama poređenja zato ne potvrđuju saldo, predznak ni izbor datuma. Proširena provjera posebno broji redove i grupe koje prolaze te uslove, a u poređenje uključuje i nenulti saldo po izrazu iz aplikacije `dindug - dinpot`.

U kontnom planu su za `4010103` i `4010105` prikazane oznake `UN`, a za `4010106` oznaka `FA` u koloni `IAS_FBA`. Četiri pregledane mjesečne tabele imaju kolone `FBA_BS`, `Finrep_BS` i `Konto`. To potvrđuje vidljivost metapodataka u korištenoj SSMS sesiji. Za odluku o dnevnom izuzetku `720` još treba provjeriti stvarnu klasifikaciju po kombinaciji konta i FinRep pozicije kroz dva mjesečna presjeka.

[Provjera pozicije 4010105](FBA-4010105-DNEVNA-RAZLIKA.sql) · [Provjera izvora za 720](FBA-720-SOURCE-CHECK.sql) · [Poređenje mjesečne klasifikacije po kontu](FBA-720-KONTO-CHECK.sql)

### 4. Mjesečni FinRep i referentni Kamakura/FBA obračun

Interni mjesečni i FBA koriste FinRep tabelu za posljednji dan odabranog mjeseca. Interni je detaljan po partiji. U trenutnoj konfiguraciji FBA računa iz sirovih FinRep stavki po klijentu. Njegov bilansni dio odgovara komponentama `K − I + P` iz internog Excela. Vanbilansni dio čine potencijalne obaveze i neiskorišteni limiti, uz izuzetak `720`. Od FBA iznosa se ne oduzimaju zasebne ispravke vrijednosti ni WCV. Interni bruto i neto zbir stoga treba porediti s odgovarajućim komponentama, uzimajući u obzir njihove različite formule.

U pregledanoj definiciji `glava.dbo.prcIAS_Eksponiranost_FBA` mjesečna grana koristi `anal_promet` i `komitent_z_m`. Treba potvrditi izbor između više mogućih vrijednosti `DatumP` za isti `datum_val`, postupanje kad `DatumP` nedostaje, te stvarne filtere i grupisanje glavnog obračuna za pravna i fizička lica. Uslov `datum_val <= @Datum` viđen je u posebnom obračunskom bloku. Poređenje treba utvrditi koji se kriterij koristi u glavnom obračunu.

Poslovna potvrda treba obuhvatiti jedan zatvoreni mjesec, npr. **30.09.2026.** ako je raspoloživ referentni rezultat, i odvojene iznose za bilans i vanbilans. Za svaku razliku treba zapisati uzrok, očekivani rezultat i pravilo. Na osnovu toga vlasnik izvještaja može potvrditi ostaje li FinRep izvor za FBA ili treba koristiti drugi odobreni izvor. Postojeća procedura uključuje upise u izvještajne podatke. Za poređenje je potreban već potvrđen izlaz ili postupak koji odobri vlasnik izvora.

[Nalazi o postojećoj proceduri i izvorima](KAMAKURA-FBA-SOURCE-FINDINGS.md)

### 5. FBA identifikatori i konkretan konflikt za nerezidentnu firmu

Potrebno je odvojeno potvrditi **šta piše u Excelu** i **po kojem broju spajamo finansijske podatke**. U koloni B FBA Excel prikazuje FBA ID za nerezidente. U koloni C kod trenutno koristi porezni broj za pravna lica i JMBG za fizička lica. Istovremeno, redovan unos nerezidentnog pravnog lica traži FBA ID i odbija porezni broj. Kako FBA generator trenutno traži popunjenu kolonu C za svako pravno lice, ispravno unesena nerezidentna firma može zaustaviti cijeli FBA izvještaj.

Treba potvrditi šta se upisuje u C za **nerezidentno pravno lice** i šta se očekuje za **nerezidentno fizičko lice bez JMBG-a**. Za finansijsko spajanje treba potvrditi koji je ključ u FinRepu i DPD izvoru. Konfiguracija podržava odobrenu vezu FBA ID-a s finansijskim ključem. Ta veza omogućava pronalazak podataka, dok popuna kolone C ostaje zasebno pravilo. Potrebna su četiri kontrolna primjera, po jedan za rezidentno i nerezidentno fizičko i pravno lice, uključujući slučaj kad nedostaje redovni finansijski ključ.

[Provjera metapodataka za DPD i identifikatore](FBA-DPD-I-IDENTIFIKATORI.sql)

### 6. DPD i WCV

**DPD.** Trenutni FBA kod na kraju mjeseca uzima najveći `Dani` za fizičko lice i najveći `DaniPrag` za pravno lice. Ako cijeli presjek za datum nedostaje, generisanje staje. Ako presjek postoji, a pojedino lice nema vrijednost, M ostaje prazno. Treba potvrditi polje, pravilo maksimuma, datum presjeka i vezu na lice, te očekivani prikaz kad lice nema kašnjenja ili kad vrijednost nedostaje. U kontrolnom uzorku treba obuhvatiti lice s više relevantnih zapisa kašnjenja. [Provjera DPD kandidata](FBA-DPD-USKLADJIVANJE.sql) · [Provjera presjeka](FBA-DPD-PRESJEK.sql)

**WCV.** Kolona i čitanje kolaterala uklonjeni su do potvrde poslovne definicije, izvora, datuma i pravila obračuna. To ne mijenja formulu izloženosti.

### 7. Obuhvat registra, nedostajući podaci i historija

Obračun uzima aktivna i verifikovana lica kojima povezanost važi na datum izvještaja. Interni obračun može nastati ako se samo dio lica spoji s finansijskim izvorom, dok FBA staje kad finansijski red nedostaje za bilo koje uključeno lice. Treba dogovoriti očekivani rezultat za lice koje poslovno nema izloženost, lice za koje izvor izričito vraća nulu i lice kojem nedostaje ključ, stavka ili obavezna klasifikacija. Za interni Excel treba potvrditi treba li korisnik dobiti pregled lica bez spoja ili postoje slučajevi koji moraju zaustaviti cijeli obračun.

Ponovno preuzimanje koristi sačuvani obračun. Novo generisanje starog mjeseca ponovo gleda trenutno aktivne i verifikovane zapise kroz njihove datume važenja. Treba potvrditi je li to prihvatljivo kad je lice u međuvremenu deaktivirano ili izmijenjeno, ili ponovni obračun mora rekonstruisati članstvo u Registru kakvo je bilo na datum izvještaja.

Broj prekoračenja u arhivi trenutno poredi izloženost pravnog lica s jednoznačnim lokalnim limitom u BAM. Treba potvrditi očekuje li se upravo taj limit ili limit koji je važio na datum izvještaja, te očekuje li se poređenje po pojedinačnom licu ili grupi. Bruto zbir u arhivi internog izvještaja potiče iz `Ukupno_Bilans_VB`. FBA arhiva koristi iznos po FBA formuli.

### 8. Predložak, trajanje i završni test

FBA predložak za kolonu E koristi naziv UIKR i navodi BAM, dok trenutni izvoz koristi naziv „Regulatorno izvještavanje“. Treba potvrditi tačan naziv i format zaglavlja koji se predaje, uključujući eventualni datum u zaglavlju. Provjeriti koje oznake za pravna lica ostaju prazne i očekuje li se popunjen opis osnova povezanosti u O za svaki red.

Na testu zabilježiti vrijeme konekcije, čitanja izvora, sačuvavanja i preuzimanja. Ako korisnik dobije poruku da rezultat generisanja nije potvrđen, prvo provjeriti je li obračun sačuvan u arhivi i razlikovati prekid prije sačuvavanja od greške pri preuzimanju. Na kraju ponovo preuzeti isti izvještaj iz arhive i provjeriti da su iznosi i obuhvat isti kao pri prvom preuzimanju.

## Šta nam treba od poslovnog tima

1. Potvrda pravila za dnevni datum i presjek na običan radni dan i oko vikenda ili praznika.
2. Potvrđen kontrolni obračun za jedan zatvoren mjesec, s bilansom, vanbilansom, ispravkama i DPD tamo gdje pripadaju. Uključiti barem jedno lice s više partija te primjer za `720` i `4010105` ako ih presjek sadrži.
3. Potvrda sadržaja FBA kolona B, C, E i M za kontrolne primjere, posebno za nerezidente i lica bez vrijednosti kašnjenja.
4. Odluka o postupanju s izostalim finansijskim redom, nultom izloženošću, historijskim obuhvatom Registra i relevantnim limitom.
5. Potvrda IT/DataHub tima da račun backenda čita potrebne izvore. Nakon toga zajedno pokrenuti sva tri izvoza i evidentirati razlike i potvrđene rezultate. Prave identifikatore i iznose razmjenjivati u odobrenom internom kanalu.
