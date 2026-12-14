# ERD: pregled i plan za fizicka i povezana lica

Ovo je plan, ne odobrenje za izmjenu seme. Postojece migracije i podaci ostaju netaknuti.

## Stanje

`RELATED_PERSONS` danas cuva identitet fizickog lica **i** osnov povezanosti, a
`RELATED_TO_PERSON_ID` predstavlja vezu s drugim fizickim licem.
`FAMILY_MEMBERS` zasebno cuva iste vrste identifikatora i porodicno stablo,
iako servis vec koristi i zapise u `RELATED_PERSONS` za clanove porodice.
`LEGAL_ENTITIES` cuva pravna lica sa svojim osnovom povezanosti.
Zato samo preimenovanje `RELATED_PERSONS` u `INDIVIDUALS` ne razdvaja identitet
od veze niti rjesava moguce duplikate.

Read-only provjera odobrene razvojne/testne baze u ovoj sesiji:

| Tabela | Ukupno | Aktivno | Neaktivno |
| --- | ---: | ---: | ---: |
| `RELATED_PERSONS` | 20 | 15 | 5 |
| `FAMILY_MEMBERS` | 0 | 0 | 0 |
| `LEGAL_ENTITIES` | 13 | 6 | 7 |

Medu aktivnim fizickim zapisima nema duplih grupa JMBG, FBA ID ili broja
pasosa (uz ignorisanje praznina i razlike velikih/malih slova); nema
nedostajucih/neaktivnih roditeljskih zapisa niti samoveza. Svih 63 kolona
u ove tri tabele koriste velika slova. S druge strane, `FBA_ID` i
`PASSPORT_NUMBER` nemaju istu SQL kolaciju u `RELATED_PERSONS` i
`FAMILY_MEMBERS`, a `FAMILY_MEMBERS` nema filtrirane jedinstvene indekse
na identifikatorima kakve `RELATED_PERSONS` ima. Nula aktivnih porodicnih
redova u ovoj bazi ne dokazuje da ih nema u drugim okruzenjima.

## Preporuceni cilj

Tri jasno razlicite odgovornosti:

1. `INDIVIDUALS`: jedan identitet fizickog lica, identifikatori,
   rezidentnost, status i audit; bez dupliciranja identiteta po osnovu
   povezanosti ili clanstva u porodici.
2. `LEGAL_ENTITIES`: identitet pravnog lica, postojeca historija i audit.
3. `RELATED_PARTY_LINKS`: osnov, tip i period svake povezanosti s bankom
   ili drugim licem, status i audit. Veza ima tacno jednog nosioca
   (`INDIVIDUAL_ID` **ili** `LEGAL_ENTITY_ID`, uz `CHECK` ogranicenje),
   a porodicna veza upucuje na drugi `INDIVIDUALS` zapis. Ako se zadrzi
   stablo, veza moze referencirati roditeljsku vezu s ogranicenjem
   protiv samoveze. Indeksi trebaju pokriti nosioca, period i aktivni status.

Ovaj model dozvoljava vise osnova ili perioda za isti identitet bez
dupliciranja maticnih podataka. Varijanta sa samo dvije tabele bila bi
jednostavnija **samo ako** poslovno pravilo garantuje najvise jednu vezu
po licu kroz cijelu historiju; trenutno to nije dokazano. Naziv
`RELATED_PARTY_LINKS` jasnije opisuje veze nego `RELATED_PERSONS`, jer
veza moze pripadati i pravnom licu.

## Redoslijed prije implementacije

1. Potvrditi s vlasnikom poslovnog procesa kardinalnost, historijske
   periode, porodicne veze i prijenos statusa/verifikacije. Ponoviti
   zbirne provjere duplikata i referenci na kopiji svakog okruzenja;
   ne ispisivati licne identifikatore u izvjestaj.
2. Popisati sve vanjske FK, audit reference, Excel/DTO ugovore i potrosace
   postojecih tabela. Definisati mapu starih numerickih ID-jeva na nove
   identitete/veze i eksplicitan izvjestaj o konfliktima. Ne spajati
   razlicite osobe samo zato sto ime odgovara.
3. Napraviti novu migraciju sa FK, `CHECK` ogranicenjima, uskladenom
   kolacijom i jedinstvenim indeksima za aktivne identifikatore; podatke
   kopirati transakcijski uz provjeru broja aktivnih **i** historijskih
   redova. U slucaju konflikta zaustaviti migraciju bez djelimicnog
   prepisivanja.
4. Prebaciti servise, uvoz/izvoz, dozvole, stablo, audit i izvjestaje
   koordinisano uz testove za vise veza po osobi, istoriju i rollback.
   Tek nakon usporedbe izlaza i odobrenja ukloniti stare tabele; povratak
   na stari kod do tada mora ostati moguc.

Ne preimenovati ni brisati zive tabele u istoj migraciji kojom se mijenja
model pristupa podacima. Izmjena produkcijske seme ide kroz postojeci
[DB change workflow](./DB-CHANGE-WORKFLOW.md).


## Mapa potrošača za promjenu modela

| Područje | Tačka provjere u kodu | Uslov prije prelaska |
| --- | --- | --- |
| Fizička lica i porodica | `RelatedPersonConfiguration.cs`, `FamilyMemberConfiguration.cs`, `RelatedPersonService.cs` | Sačuvati odvojene stare ID-jeve za identitet i vezu. Rekonstruisati samoreferencu fizičkog lica i roditeljsku vezu porodice. |
| Pravna lica | `LegalEntityConfiguration.cs`, `LegalEntityService.cs`, `LegalEntityService.Import.cs` | Sačuvati ključeve klijenta i identifikatore registra. Prenijeti poslovnu povezanost na vezu tek kad se potvrdi pravilo statusa i historije. |
| API, Excel i audit | `Backend/DL/DTO/RelatedPersons/`, `Backend/DL/DTO/LegalEntity/`, `RegistryWorkbookSqlRoundtripTests.cs`, `20261120202030_UseRegistryAuditConcurrencyAndLabelPermissions.cs` | Zadržati postojeću reprezentaciju za potrošače tokom prelaska. Stare audit reference moraju ostati pretražive. |
| Izvještavanje | `ReportService.cs` i `ReportService.Fba.cs` | Uporediti skup lica prema stanju na isti datum, zbir izloženosti i broj klijenata. Višestruke veze ne smiju udvostručiti iznose. |

Pokrenuti [ERD-PREFLIGHT.sql](./ERD-PREFLIGHT.sql) na kopiji svakog relevantnog okruženja. Skripta vraća zbirne podatke o aktivnim i historijskim redovima, moguće preklapanje identiteta između izvora i metapodatke za strane ključeve, kolacije i indekse. Preklapanje identifikatora je konflikt za pregled. Odluku o spajanju treba potvrditi na poslovnom primjeru.

Za mapiranje predvidjeti kompozitni ključ **stara tabela + stari ID**. Isti broj u dvije stare tabele nije isti zapis. Za svaki red mora postojati sljediv novi ID ili evidentiran konflikt. Više starih redova mogu dijeliti novi identitet samo nakon potvrde, uz zasebne veze za periode i osnove koje treba sačuvati. Na kopiji baze provjeriti broj mapiranih redova, strane ključeve, ponovljivo pokretanje i povratak na prethodni kod prije uklanjanja starih tabela.

Otvorena poslovna pitanja su dopušteni preklopi perioda, smjer porodične veze, nosilac statusa verifikacije i pravilo za izbor obuhvata izvještaja kad osoba ima više aktivnih veza. To su ulazi za ograničenja, mapu podataka i testove migracije. Bez njih se ne može sigurno završiti migracija i prelazak aplikacije na novi model.

## Prioriteti za ostatak modela

| Područje | Trenutna struktura | Preporuka |
| --- | --- | --- |
| Registar i izvještaji | Identitet i povezanost dijele red. Izvještaji traže verifikovana lica po periodu. | Početi s razdvajanjem identiteta i veze. Pri obračunu najprije formirati skup jedinstvenih klijenata na datum presjeka, zatim dohvatiti izloženost. |
| Limiti i kapital | Limit ima zasebne reference na pravno lice i kapital. | Dokumentovati značenje svake reference i uporediti redove s historijom kapitala prije modeliranja novih FK. |
| Šifrarnici i prevodi | Generička polja tipa ID15 i ID17 zavise od definicije. Aplikacija čita jezike i pakete kao zasebne kataloge. | Zadržati dva jezička šifrarnika kao poslovni izvor. U modelu eksplicitno opisati jedinstvenost jezika i ključa resursa te popisati potrošače generičkih kolona prije preimenovanja. |
| Audit i izvještajni presjeci | Audit i sačuvani izvještaji čuvaju podatke o ranijem stanju. | Čuvati sljedivost starih ID-jeva. Zadržati historijske presjeke kako bi preuzeti izvještaj sačuvao originalne iznose nakon izmjena registra. |
| Prava i notifikacije | Korisnik–rola i rola–dozvola su spojne tabele. Notifikacija i pokušaji isporuke imaju zasebne odgovornosti. | Ove granice zadržati. Provjeriti jedinstvenost aktivnih dodjela i politiku čuvanja historije nakon brisanja korisnika. |

## Potvrđeno pravilo za povezana lica i verifikaciju

Jedno lice može imati više istovremeno povezanih lica. Postojeći strani ključ na jednom zapisu već dopušta da više zapisa pokazuje na istog nosioca, što treba zadržati pri prelasku na zasebne veze.

Zapis može verifikovati drugi aktivni korisnik s pravom izmjene. Autor i verifikator moraju imati aktivnu rolu FL za fizička lica ili PL za pravna lica. Samoverifikacija je zabranjena. Verifikacija se trenutno odnosi na postojeći zapis registra. Kod prelaska na zasebne veze treba prenijeti porijeklo i status tog zapisa te provjeriti obuhvat izvještaja na isti datum.
