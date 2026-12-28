# Objavljivanje korisničkog vodiča na Confluence

Ova stranica je namijenjena uredniku dokumentacije, a ne poslovnom korisniku. Sadržaj za korisnike nalazi se u [BUSINESS-USER-GUIDE.md](BUSINESS-USER-GUIDE.md). Postojeća [tehnička i poslovna projektna dokumentacija](RELATED-PARTIES-REGISTER-CONFLUENCE.md) ostaje zaseban dokument.

## Preporučena struktura

Glavna Confluence stranica: **Registar povezanih lica – korisnički vodič**.

Može se kopirati kompletan vodič na jednu stranicu s makroom Table of Contents ili podijeliti na podstranice:

| Podstranica | Odjeljci |
|---|---|
| Početak rada, pristup i korisničke role | 1–3 |
| Pravna lica | 4 |
| Fizička lica i porodične veze | 5 |
| Verifikacija | 6 |
| Excel uvoz i izvoz | 7 |
| Kapital i limiti | 8–9 |
| Regulatorno izvještavanje | 10 |
| Notifikacije i upravljanje periodom | 11–12 |
| Poslovna administracija | 13 |
| Pitanja, podrška i kontrolne liste | 14–15 |
| Funkcionalnosti u pripremi | 16; držati odvojeno od uputa |

1. Otvoriti Markdown vodič na GitHubu u prikazu dokumenta (ne Raw), kopirati formatirani sadržaj na Confluence i provjeriti naslove, tabele i liste u editoru. Ako editor ne zadrži format, prenijeti sadržaj po sekcijama.
2. Dodati Table of Contents / sadržaj na vrh stranice, ako je dostupan.
3. Preuzeti PNG datoteke iz foldera [images/business-guide](images/business-guide) i dodati kao priloge na odgovarajuću Confluence stranicu. Zamijeniti relativne Markdown veze slikama iz priloga.
4. Provjeriti da su UAT i PROD adrese i verzija aktualne za publiku. UAT koristiti za obuku i test, ne za neodobrene produkcijske podatke.
5. Ograničiti pristup Confluence stranici na odobrenu internu publiku. Prije objave pregled obaviti s poslovnim vlasnicima modula; vodič je opis implementiranog ponašanja, a ne pravna/regulatorna specifikacija.
6. Nakon usaglašavanja i implementacije novih zahtjeva ažurirati vodič, posebno odjeljke 4, 5 i 16, te provjeriti screenshotove, predloške i korisničke role.

## Priložene ilustracije

Sve tri PNG slike su originalni dijagrami poslovnih tokova; nisu screenshotovi aplikacije i ne sadrže podatke Banke ili testnih korisnika.

| Datoteka | Mjesto u vodiču |
|---|---|
| [flow.png](images/business-guide/flow.png) | 6 – verifikacija |
| [import.png](images/business-guide/import.png) | 7.2 – Excel uvoz |
| [report.png](images/business-guide/report.png) | 10.3 – regulatorno izvještavanje |

## Plan stvarnih screenshotova iz UAT-a

Stvarni UAT ekran nije bio dostupan prilikom pripreme vodiča. Fotografije iz ranije komunikacije nisu korištene kao dokumentacijski screenshotovi jer prikazuju stariju verziju i mogu sadržavati osjetljive podatke. Prije objave preporučuje se dopuniti sljedeće slike iz aktuelne verzije, koristeći odobrene testne ili potpuno maskirane podatke.

| Predloženi naziv | Odjeljak | Šta prikazati |
|---|---|---|
| 01-pregled.png | 2.2 | Početna stranica i bočni meni. |
| 02-moj-profil.png | 2.3 | Role i ekran zahtjeva za dodatnu rolu bez stvarnog imena/e-maila. |
| 03-pravna-lica.png | 4.1 | Tabela i akcije za pravna lica. |
| 04-pravno-lice-rezident.png | 4.2 | Forma za rezidenta, obavezna polja i GCC. |
| 05-pravno-lice-nerezident.png | 4.2 | Odabir nerezidenta i FBA ID polje. |
| 06-fizicko-lice-identitet.png | 5.1 | Prvi korak forme, bez stvarnih identifikatora. |
| 07-fizicko-lice-povezanost.png | 5.2 | Drugi korak forme, datum do bez obavezne oznake. |
| 08-uza-porodica.png | 5.3 | Izabrani osnov uže porodice, fiksne DA/NE vrijednosti i odabir povezanog lica. |
| 09-stablo-povezanosti.png | 5.4 | Sintetički primjer povezanih lica u stablu. |
| 10-verifikacija.png | 6 | Nacrt i akcija verifikacije drugog ovlaštenog korisnika. |
| 11-excel-predlozak.png | 7.1 | Predložak s relevantnim zaglavljima, bez stvarnih podataka. |
| 12-rezultat-uvoza.png | 7.2 | Primjer rezultata uspješnih i odbijenih redova na testnim podacima. |
| 13-kapital.png | 8 | Aktivni kapital, kapital na datum i historija, s odobrenim sintetičkim iznosima. |
| 14-limit.png | 9 | Forma za novi limit i lista pravnih lica, s testnim zapisima. |
| 15-izvjestaji.png | 10 | Dugmad, izvještajni mjesec i arhiva samo sa sintetičkim podacima. |
| 16-notifikacije.png | 11 | Sve/nepročitane obavijesti, bez stvarnih ličnih podataka. |
| 17-period.png | 12 | Status i zahtjevi za otključavanje perioda. |
| 18-korisnici-i-role.png | 13 | Prikaz rola ili zahtjeva, bez identiteta stvarnih korisnika. |
| 19-sifrarnici.png | 13.3 | Kategorija i aktivne vrijednosti šifrarnika. |
| 20-audit.png | 13.4 | Detalji promjene sintetičkog zapisa, bez stvarnih identifikatora. |
| 21-novosti-u-verziji.png | 13.5 | Verzija i prikaz izmjena, bez nepotrebnih tehničkih/ličnih podataka. |

Snimati samo relevantni dio ekrana, po mogućnosti u svijetloj temi i s konzistentnim jezikom. Ukloniti stvarne JMBG, brojeve pasoša, FBA ID, interne klijentske brojeve, imena, adrese, izloženosti, korisničke identitete i druge povjerljive vrijednosti. Ne snimati SQL konzolu, terminale, tokene ili konfiguraciju. Slike nazvati prema listi i dodati smislen opis ispod slike.

## Izvor i provjera sadržaja

Pregledana grana: development, commit `c4e18c56b7c89cb4f4c6ba838cded39343250a18` (22.12.2026, datum pripreme vodiča). Polazni izvori:

- `RelatedPartiesRegisterPortal/Components/Pages/`: Home, LegalEntities, PhysicalPersons, Limits, Capital, Reports, Notifications, Period, Users, RoleRequests, RoleCatalog, CodeLists, Audit, MyProfile, Guide i ReleaseNotes.
- `RelatedPartiesRegisterPortal/Components/Registry/`: forme i validacije pravnih/fizičkih lica, kapitala i limita.
- `RelatedPartiesRegister/BL/Services/`: LegalEntityService (uključujući import), RelatedPersonService, CapitalService, LimitService.
- `RelatedPartiesRegister/Helpers/RegistryVerification.cs`, `Helpers/Policies/ImmediateFamilyPolicy.cs`, `Helpers/Constants/RolePermissionMatrix.cs`.
- Bosanski tekstovi u `RelatedPartiesRegisterPortal/Tests/Fixtures/Localization/bs.json` kao pomoć za nazive na ekranima. Kod ima prednost ako je stariji tekst zastario.
- Dokumentacija `docs/RELATED-PARTIES-REGISTER-CONFLUENCE.md` i dostavljeni poslovni komentari HR-a i sastanka iz decembra (nedovršene odluke nisu predstavljene kao implementacija).

Ključne razlike u odnosu na starije upute: Datum do je opcioni; FL brisanje je trajno uz zaštitu porodičnih veza; GCC je obavezan kada je bankovni izvor konfiguriran; verifikator i autor dijele PL/FL rolu; FBA, dnevni i mjesečni izvještaji su različiti tokovi; HR matrica, opcionalnost JMBG-a i automatika velike izloženosti nisu potvrđene kao realizovane.

Ovo je pregled izvornog koda, ne dokaz UAT izvršavanja svih scenarija. Nazive, prava u konkretnom okruženju i stvarno ponašanje operativnih izvora potvrdite pri poslovnom pregledu prije objave.
