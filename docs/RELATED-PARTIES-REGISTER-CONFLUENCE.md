# Related Parties Register — Registar povezanih lica

**Integrisana poslovna, funkcionalna, tehnička i operativna dokumentacija**

| Document Information | Vrijednost |
|---|---|
| Document ID | RPR-DOC-001 |
| Application baseline | development; aplikativni commit `c4e18c56b7c89cb4f4c6ba838cded39343250a18`; dokumentacijski HEAD `67dbd84c24460f1657934c31c0c119b80f3ae8de` (nije potvrda deployanog taga) |
| Document version | 1.4 — finance, verifikacija, release notes, HR backlog i korisnički vodič |
| Status | Draft — za poslovnu, arhitektonsku, sigurnosnu i operativnu reviziju |
| Datum | 22.12.2026. |
| Organizacijska jedinica | Data Core Stream (prema izvornoj specifikaciji) |
| Document Owner / Reviewer / Approver | TBD — imenovati odgovorne osobe |
| Klasifikacija | Interno; konačnu klasifikaciju potvrđuje vlasnik informacija |
| Namjena | Confluence master dokument; svaki naslov druge razine može biti zasebna stranica |

## 00. Home & Documentation Governance

### 00.1 Svrha, navigacija i odobreni plan

Ovaj dokument je centralni referentni materijal za poslovanje, razvoj, QA, Information Security, infrastrukturu, DBA, podršku i reviziju. README je praktični vodič repozitorija; ova specifikacija objašnjava poslovne razloge, ugovore, kontrole, implementaciju i evidenciju. Održavati samo jednu autoritativnu definiciju svakog pravila; ostale stranice referenciraju ID. Za Confluence kopirati cjeline 00–21, kreirati podstranice prema podnaslovima i zamijeniti interne reference linkovima. Za Mermaid dijagrame koristiti odobreni macro ili ih renderirati i uvesti kao sliku; tekstualni izvori ostaju u dokumentu.

**Odobreni plan / kontrolna lista opsega (ne uklanjati):** 00 Governance; 01 Business Overview; 02 Stakeholders/Actors/RACI/RBAC; 03 Business Processes; 04 BRD/SRS; 05 Use Cases; 06 Business Rules/Decision Tables; 07 Functional Modules; 08 NFR; 09 HLD/C4; 10 LLD/Service Catalogue; 11 Database/ERD/Data Dictionary/CRUD/Migration; 12 API/Integrations; 13 Security/SSO/Threat Model; 14 Reporting/Data Lineage; 15 Infrastructure/Deployment; 16 QA/RTM; 17 Operations/Support/DR; 18 User/Admin Manuals; 19 Release/Change; 20 ADR; 21 Appendices/Glossary/Risks/Handover. Plan uključuje dijagrame konteksta, kontejnera, komponenti, deploymenta, tokova, use caseova, stanja, ERD i trust boundaries. Odobrenje plana nije odobrenje sadržaja dokaza.

### 00.2 Metodologija i status

Pristup inspirisan ISO/IEC/IEEE 29148:2018 (zahtjevi), ISO/IEC/IEEE 42010:2022 (architecture description), ISO/IEC 25010:2023 (quality model), ISO/IEC/IEEE 29119-3:2021 (test documentation), OWASP ASVS (security verification), BABOK, BPMN 2.0, UML, C4, OpenAPI, ADR i ITIL praksama. Nije izjava o certifikaciji ili formalnoj usklađenosti. Modeli u Markdown/Mermaid su čitljivi ekvivalenti, ne formalni BPMN XML ni pun UML model.

| Status | Definicija |
|---|---|
| Confirmed in code | Vidljivo u navedenom source baselineu; ne dokazuje runtime |
| Business requirement | Iz poslovnog dokumenta ili odobrenog zahtjeva; tačnost odobrava Business Owner |
| Proposed | Predložena kontrola, vlasnik ili cilj; nije postojeći SLA |
| TBD / verify | Nedostaje odluka, dokaz ili stvarna UAT/PROD provjera |
| Tested | Koristiti tek uz datum, okruženje, commit i test evidence |
| Approved / Published / Obsolete | Nakon odgovarajućeg review i odobrenja |

ID: BR (poslovni), FR (funkcionalni), UC (use case), RULE (poslovno pravilo), NFR, MOD, TC, ADR, RISK. Revizija po releaseu i nakon promjene procesa, konfiguracije, schema/API ili sigurnosnog zahtjeva. Vlasnik dokumentacije održava change history; poslovni vlasnik odobrava pravila, arhitekt/DBA/security tehničke kontrole, QA ishod testiranja. Ne kopirati stvarne produkcijske podatke, tajne, tokene, keytab ili cijele privatne logove.

### 00.3 Izvori i ograničenja

- Source baseline: backend `RelatedPartiesRegister/`, portal `RelatedPartiesRegisterPortal/`, `README.md`, `.github/workflows/`, EF snapshots, `DBScripts/`, testovi.
- S1: `requirements/[Related Parties Register] Prepravke.docx` (30.10.2026; finansijska komunikacija, logovi, guide, release notes). S2: `requirements/Registar povezanih lica - prepravke 20112026.docx` (sadržaj datiran 26.11.2026; DB, HR i uloge). S3: `requirements/regulatorno izvjestavanje fajlovi/` (mapping/workbooks i MSG). Stari PDF eksplicitno zanemariti.
- Bankarska politika iz dogovora 17.12.2026: bez aplikativnih stored procedura, view i trigger dozvoljeni; jedan IIS worker po okruženju; centralni SPNEGO/Kerberos SSO.
- Ovaj dokument predstavlja source pregled, ne potvrdu stvarnog stanja SQL servera, Keycloak/3scale konfiguracije, logova, pravnih obaveza ili izvršenih UAT testova. Finansijske formule potvrditi s odobrenim mappingom i Finance/Risk vlasnicima. Specifikacije i implementacija nisu automatski identične.
- Historija: 1.0 — inicijalni draft; 1.3 — JWT/hosting/onboarding; 1.4 (22.12.2026) — pregled izmjena od `f144d447db367f5a4233929dbe911fc840c3e269` do navedenog development HEAD-a. EF snapshot nije mijenjan u pregledanom rasponu; generisani data dictionary/DTO inventar zadržava izvornu bazu i nije regenerisan. Runtime provjere i deployment status ostaju odvojeni.
- [Business user guide](BUSINESS-USER-GUIDE.md), [Confluence izdanje](BUSINESS-USER-GUIDE-CONFLUENCE.md), [Regulatory reporting UAT](REGULATORY-REPORTING-UAT.md).

## 01. Business Overview — BRD

### 01.1 Executive Summary

Registar povezanih lica je interna aplikacija za vođenje podataka o fizičkim i pravnim licima povezanim s bankom, njihovim međusobnim vezama, limitima, kapitalu, verifikaciji, kontrolisanim periodima i finansijskom izvještavanju. Centralni registar smanjuje ručnu evidenciju i omogućava konzistentne validacije, odgovornost za promjene i pripremu izvještaja na osnovu odobrenih izvora. Aplikacija nije izvorni core banking, IAM ili finansijski ledger; preuzima referentne i finansijske podatke prema integracijskom ugovoru.

| BR | Poslovni cilj | Kriterij prihvatanja |
|---|---|---|
| BR-01 | Jedinstvena evidencija FL/PL i veza | Validan zapis vidljiv, bez nedozvoljenog duplikata; veze konzistentne |
| BR-02 | Kontroli pristup i verifikaciju | Neovlašteni ne mijenja podatke; autor ne potvrđuje vlastiti unos |
| BR-03 | Kapital, limiti i izvještavanje | Odabrani presjek, odobren mapping i usklađeni agregati |
| BR-04 | Kontrola perioda | Zaključan period sprečava nedozvoljene izmjene; zahtjevi su evidentirani |
| BR-05 | Efikasan rad | Pretraga, predlošci, import i export bez zaobilaženja poslovnih pravila |
| BR-06 | Odgovornost i informisanje | Pratljive izmjene, uloge i relevantne HR/administrativne notifikacije |
| BR-07 | Održivost i integracija | SSO, centralni API Gateway, kontrolisani DB release, dokumentacija i podrška |

**In Scope:** moduli 07, poslovne kontrole 06, API, DB, integracije, lokalizacija, testovi, deployment i podrška. **Out of Scope:** izdavanje Kerberos ticketa ili upravljanje YubiKey uređajima; promjena bankarskog master data/ledger sistema; automatsko regulatorno podnošenje ili certifikacija; neodobrena produkcijska migracija. **Zavisnosti:** centralni IAM, gateway, mreža/CA, SQL, DataHub, odobrena mjesečna finansijska podloga, mail servis, DBA i poslovni vlasnici. **Ograničenja:** bez vlastitih procedura, bez DDL prilikom OCP starta, runtime lokalizacija iz baze, jedno-worker IIS sesije.

Mjere uspjeha (predložene): stopa validnih uvoza, broj neusaglašenih zapisa, broj otvorenih zahtjeva, broj neisporučenih notifikacija, vrijeme odziva po modulu, tačnost/reconciliation izvještaja. Ciljne vrijednosti i regulatorna klasifikacija nisu utvrđene; odobriti prije formalnog acceptance.

## 02. Stakeholders, Actors & Responsibilities

### 02.1 Akteri i RACI

Primarni akteri su FL/PL operateri, korisnici kapitala i limita, verifikatori, izvještajni korisnici, HR, administrator, IT admin i gost. Sekundarni akteri: centralni Identity Provider, DataHub, finance source, email servis. Stakeholderi: Business Owner (svrha/pravila), Data Owner (kvalitet, pristup), Finance/Risk (mapping i izvještaji), Application Owner, Data Core development, QA, DBA, IAM, API Gateway/OCP, IIS i Information Security/Privacy, Application Support, revizija. Imena, kontakti i eskalacija se potvrđuju, ne zaključuju na osnovu uloge.

Predložena RACI matrica (R izvršava, A odgovara, C konsultovan, I informisan):

| Aktivnost | Business/Data Owner | Dev | QA | DBA | Infra/IAM/Security | Support |
|---|---|---|---|---|---|---|
| Poslovna pravila i mapping | A/R | C | C | C | I | I |
| Implementacija/API | C | A/R | C | C | C | I |
| Funkcionalno/UAT testiranje | A | C | R | C | C | I |
| DB cutover | C | C | C | A/R | I | I |
| SSO, TLS, gateway, IIS | I | C | C | I | A/R | C |
| Security review | C | R | C | C | A | I |
| Incident i eskalacija | C | C | I | C | C | A/R |
| Release acceptance | A | R | R | C | C | I |

### 02.2 Uloge i efektivna prava

| Bootstrap naziv | Poslovna svrha | Pravilo |
|---|---|---|
| FL | Fizička lica | FL_VIEW/CREATE/EDIT/DELETE prema stvarnoj dodjeli |
| PL | Pravna lica | PL_VIEW/CREATE/EDIT/DELETE prema stvarnoj dodjeli |
| kapital | Kapital | KAPITAL_*; endpointi upisa koriste CapitalEdit |
| limiti | Limiti | LIMITI_* |
| HR | HR pregled/obavijesti | S2 traži samo VIEW poslovnih modula, bez period/admin; provjeriti stvarne grantove |
| admin | Administracija | ADMINISTRATION_VIEW/MANAGE, dodatne funkcije prema katalogu |
| IT_ADMIN | Release notes | RELEASE_NOTES_MANAGE uz baseline |
| gost | Ograničeni baseline | Za podobnu aktivnu identitetu bez eksplicitne uloge; nije proizvoljno dodjeljiva |
 
Runtime katalog uloga i grantova je baza, nazivi u kodu nisu fiksni allow-list. Uloge se kombinuju; efektivna prava čitati iz aktualnog profila i provjeravati na API-u. Ne poistovjećivati Keycloak tehničke uloge i aplikativne dozvole. Matrica akcija: VIEW → čitanje, CREATE → unos/import, EDIT → promjena, DELETE → brisanje gdje endpoint postoji; izvještaji imaju zaseban VIEW i EXPORT/generate policy, period VIEW/MANAGE, šifrarnici VIEW i administrativne kontrole izmjena, audit administrativnu kontrolu. Precizan policy po endpointu je u cjelini 12; stvarni role→permission export odobriti na UAT/PROD bez ličnih podataka. Separation of Duties: verifikator nije autor zapisa; autor i verifikator moraju imati istu aktivnu namjensku FL/PL ulogu, uz edit permission verifikatora; sam admin grant nije dovoljan. Autor mora biti jednoznačno utvrđen iz aktivnog korisničkog zapisa; admin ne uklanja sebe ili zadnjeg aktivnog admina; odvajanje DBA, release i poslovnog odobravanja.

## 03. Business Process Documentation

### 03.1 Pregled procesa (BPMN-style)

```mermaid
flowchart TD
 A([Zahtjev za evidenciju]) --> B[Ovlašteni operater bira FL ili PL]
 B --> C[Unos ili Excel import]
 C --> D{API validacija i period otvoren?}
 D -- Ne --> E[Greška/tačan red i polje] --> C
 D -- Da --> F[Upis i audit]
 F --> G[Drugi ovlašteni korisnik provjerava]
 G --> H{Verifikacija dopuštena?}
 H -- Ne --> I[Ispravka ili odbijanje akcije] --> C
 H -- Da --> J[Evidentirana verifikacija]
 J --> K[Izvještajni presjek]
 K --> L([Kontrolisani export])
```

| Proces | Ulaz / akter | Aktivnosti i odluke | Rezultat / izuzetak |
|---|---|---|---|
| P-01 FL | Ovlašteni FL; identitet, osnov | Validacije rezidentnosti, duplikata i veza, save | Zapis/audit; neispravan unos odbijen |
| P-02 PL | PL; porezni/matični/GCC | Lookup, jedinstvenost, povezivanje | Zapis ili razlog neuspjele pretrage |
| P-03 Veze/porodica | FL; povezano lice | Provjera postojanja, tipa, graph pravila; save/delete | Konzistentno stablo; nedozvoljena veza odbijena |
| P-04 Izmjena/brisanje | Ovlašteni operater | Zaključavanje, prava, zavisnosti, konkurentnost | Promjena/audit ili konflikt |
| P-05 Verifikacija | Drugi korisnik | Učitaj stanje, provjeri autorstvo, verifikuj | Upis provjere; autor ne može potvrditi |
| P-06 Import/export | Operater | Preuzmi predložak, validiraj redove, prijavi greške; export | Podaci/greške ili workbook |
| P-07 Kapital/limiti | Nadležni operater | Datum, tip i veza s pravnim licem, pravila iznosa | Trenutni/historijski presjek |
| P-08 Izvještaj | Reporting korisnik | Period, izvori, generisanje snapshot, provjera i download | Izvještaj ili označen neautoritativni rezultat |
| P-09 Period | Upravitelj perioda | Zaključavanje, zahtjev, review/odbijanje/dodatne informacije | Kontrolisano otključavanje ili ostaje zaključan |
| P-10 Uloge | Korisnik/admin | Zahtjev, review, dodjela; transfer ako treba | Ažuriran grant i audit/notifikacija |
| P-11 Šifrarnici | Ovlašteni admin | Definicija/vrijednosti, CSV validacija i ažuriranje | Aktivne opcije i prevodi |
| P-12 Notifikacije | Poslovni događaj/worker | Staging, red isporuke, evidentiranje/ponovni pokušaj | In-app/email ili evidentirana greška |
 
```mermaid
flowchart LR
 U[Zahtjev za otključavanje] --> R{Review}
 R -->|Dodatne informacije| Q[Odgovor podnosioca] --> R
 R -->|Odbijeno| X[Period ostaje zaključan]
 R -->|Odobreno| Y[Otključavanje po pravilima]
 Y --> Z[Audit i obavijest]
 X --> Z
```

Dijagram opisuje poslovna stanja, ne numeričke statuse iz baze. Zasebni automatski lock: AutoLockHostedService provjerava u 08:00 server-local posljednji radni dan mjeseca; propuštena provjera na restartu se ne izvršava retroaktivno. Provjeriti kalendar i time zone (Europe/Sarajevo).

## 04. Business & Functional Requirements — SRS

Svi FR ispod su rekonstrukcija cilja iz koda/S1/S2, za odobrenje vlasnika. Svaki kriterij ima odgovarajući TC u 16 (isti sufiks). Prioritet Must za kontrole/integritet; Should za pogodnost/guide. Status: code-observed gdje je navedena implementacija; nema tvrdnje test pass.

| FR | BR | Zahtjev (sistem mora) | Acceptance / UC |
|---|---|---|---|
| FR-01 | BR-07 | Autentikovati centralnim SSO, bez lokalne lozinke | UC-01; validan SSO ulazi, nevalidan 401 |
| FR-02 | BR-02 | Provjeriti aktivan lokalni identitet i DB grant na svakom zaštićenom API-u | UC-02; bez prava 403 |
| FR-03 | BR-01 | Kreirati, prikazati, izmijeniti i kontrolisano brisati FL | UC-03; validan ID, duplikat odbijen |
| FR-04 | BR-01 | Upravljati PL i pretraživati bankarske reference | UC-04; validan GCC i identitet; outage razlikovan |
| FR-05 | BR-01 | Održavati dozvoljene porodične i druge veze | UC-05; nedozvoljen graph odbijen |
| FR-06 | BR-02 | Kontrolisati verifikaciju različitim akterom | UC-06; autor nema pravo potvrditi svoj unos |
| FR-07 | BR-03 | Održavati datirani kapital i historiju | UC-07; as-of i export konzistentni |
| FR-08 | BR-03 | Održavati limite po pravnom licu/klijentu | UC-08; važeći tip i identitet |
| FR-09 | BR-03 | Generisati dnevne/mjesečne izvještaje i omogućiti download | UC-09; nijedna nepotvrđena podloga ne označava se autoritativnom |
| FR-10 | BR-04 | Zaključati period i upravljati zahtjevom za otključavanje | UC-10; zabranjena mutacija 423 |
| FR-11 | BR-05 | Import/export FL/PL/limita, uz backend validacije | UC-11; rezultat po redu i validan workbook |
| FR-12 | BR-05 | Upravljati DB šifrarnicima i CSV uvozom | UC-12; opcije iz aktivnog codebooka |
| FR-13 | BR-02 | Upravljati korisnicima, katalogom i zahtjevima za uloge | UC-13; uniqueness i zaštita admina |
| FR-14 | BR-06 | Pratiti poslovne događaje i isporuku obavijesti | UC-14; read stanje i delivery odvojeni |
| FR-15 | BR-06 | Prikazati audit odgovornim korisnicima | UC-15; događaj i actor evidentirani |
| FR-16 | BR-05 | Koristiti runtime jezike i resurse iz baze | UC-16; promjena aktivnog jezika i prevoda |
| FR-17 | BR-07 | Prikazati tracked release notes i historiju deploymenta | UC-17; odgovarajuća verzija, edit samo uz pravo |
| FR-18 | BR-07 | Komunicirati front→3scale→API, čuvati sigurnu sesiju | UC-18; prefiks očuvan, token validiran |
| FR-19 | BR-06 | Evidentirati status email isporuke bez izlaganja adresata u operativnom logu | UC-14; mail log kontrolisan |
| FR-20 | BR-07 | Pružiti razumljiv vodič i sigurnu obradu greške | UC-20; korisnik vidi razlog ili trace ID |

## 05. Use Case Specification

Standardni preduslovi za UC-02–20: validna sesija, aktuelna ovlaštenja, dostupni potrebni sistemi; mutacije samo u dozvoljenom periodu. Trigger je odabir odgovarajuće akcije. Zajednički exception flow: 401/SSO challenge, 403 bez prava, 423 period, validation/problem details, 409 gdje konkretni endpoint signalizira konflikt; mrežna greška ne smije biti predstavljena kao nepostojeći podatak. Svaki uspješan poslovni upis ima postcondition u bazi i audit gdje servis to implementira; read ne stvara poslovni zapis. Svi UC povezani s istim brojem FR/TC osim navedenih.

| UC / primarni akter | Main success flow | Alternativa / izuzetak | Postcondition |
|---|---|---|---|
| UC-01 Korisnik | Otvori /app; OIDC challenge; centralni ticket; callback; sesija | Nedostaje ticket/SSO, IAM politika može zahtijevati interakciju; nevažeći token odbijen | Autentikovan portal, identitet vezan za DB profil |
| UC-02 Korisnik/API | Učitaj profil/grant; odaberi ekran; API provjeri policy | Neaktivan profil ili uskraćen grant | Samo dozvoljena operacija |
| UC-03 FL | Novi zapis; popuni identitet i osnov; validiraj; save; list | Duplikat, nevažeći FBA/JMBG, nedozvoljeno brisanje | FL upisan/promijenjen ili odbijen |
| UC-04 PL | Pretraži broj/naziv u DataHub; izaberi rezultat/GCC; potvrdi | Nema rezultata, više, outage, nevalidan ID | PL konzistentno upisan |
| UC-05 FL | Odaberi postojeće povezano lice i vrstu; pregled stabla; potvrdi | Samopovezivanje, krug, nedozvoljena veza | Veza i graph konzistentni |
| UC-06 Verifikator | Učitaj zapis; provjeri stanje; odaberi verifikaciju | Isti autor, izmijenjen zapis ili zaključavanje | Verifikacija zabilježena uz actor |
| UC-07 Kapital | Unesi iznose i datum; save; pregled as-of/historije | Neispravan iznos/datum ili postojeći presjek prema API pravilu | Datirana vrijednost dostupna |
| UC-08 Limiti | Odaberi PL/klijenta, tip, iznos i relevantan datum; save | Neaktivan tip/invalidan podatak | Limit povezan i prikazan |
| UC-09 Reporting | Odaberi period; generate; pregled provenance; export | Nedostupan finance izvor, neautoritativni snapshot, nedostaje pravo generate | Snapshot ili kontrolisana greška |
| UC-10 Period | Zaključaj; zahtjev uz razlog; review; odluka/odgovor | Odbijanje, dodatna informacija, konkurentnost | Status perioda/zahtjeva i audit |
| UC-11 Operater | Preuzmi template; popuni; upload; pregled ishoda; export | Nevalidan red/polje, prevelik/nečitljiv fajl | Validni podaci prema import policy; lista grešaka |
| UC-12 Admin | Definiši/uredi codebook; CSV dry-run; potvrdi | Dupli/invalidni kod, nedozvoljena izmjena | Aktivne opcije/prevodi |
| UC-13 Korisnik/admin | Zahtjev uloge + napomena; review; approve/reject; administracija | Dupli user, self/last admin, transfer obavezan | Dodijeljeni/odbijeni grant i audit |
| UC-14 Worker/HR | Stage događaj; kreiraj isporuku; obradi kanal; korisnik pročita | Mail endpoint nedostupan; ponovni pokušaj po implementaciji | Read i delivery stanja nezavisna |
| UC-15 Auditor/admin | Filtriraj audit po vremenu/akciji; pregled promjene | Nema grant ili nema rezultata | Čitanje odobrene evidencije |
| UC-16 Korisnik/admin | Izaberi aktivni jezik; učitaj pack; render | Nedostajući ključ/default/posljednji pack | UI prikazan u dostupnom jeziku |
| UC-17 IT Admin | Pregled tracked verzije i commitova; komentar; save | Neispravan payload ili nema manage grant | Verzija i komentar dostupni |
| UC-18 Portal | Uzmi važeći token; pozovi relativnu rutu kroz 3scale; rezultat | Refresh, 401/403, timeout, gateway mapping | Siguran odgovor bez browser bearer izlaganja |
| UC-20 Korisnik | Otvori Guide; odaberi funkciju; u slučaju greške zabilježi trace | Nedostupan eksterni izvor | Korisnik zna sljedeći korak |

```mermaid
flowchart LR
 FL((FL)) --> U1[UC-03 FL]
 FL --> U2[UC-05 Veze]
 PL((PL)) --> U3[UC-04 PL]
 V((Verifikator)) --> U4[UC-06 Verifikacija]
 R((Reporting)) --> U5[UC-09 Izvještaji]
 A((Admin)) --> U6[UC-13 Pristup]
 HR((HR)) --> U7[UC-14 Notifikacije]
 IT((IT Admin)) --> U8[UC-17 Release Notes]
```

## 06. Business Rules & Validation

| RULE | Pravilo | Implementacijski trag / provjera |
|---|---|---|
| RULE-01 | FL rezidentnost određuje obavezne identifikatore; JMBG validacija i passport/FBA gdje primjenjivo | JMBGValidator, RelatedPersonValidator, RelatedPersonService |
| RULE-02 | FBA ID najviše 10 cifara; jedinstvenost u relevantnom domenu; bez automatskog pretvaranja u nepouzdanu Excel numeriku | Registry validators/DTO; boundary TC-03 |
| RULE-03 | PL porezni/matični identifikatori po rezidentnosti, obavezan GCC po pravilu; bankarski lookup mora razlikovati missing/ambiguous/outage | TaxNumberValidator, LegalEntityService, BankReferenceSource |
| RULE-04 | Porodična veza mora referencirati postojeće lice; bez ciklusa, samopovezivanja ili nevažećih veza | RelatedPersonService, RegistryModelConfiguration, compatibility triggers |
| RULE-05 | UZA_PORODICA primjenjuje server-side ImmediateFamilyPolicy; za drugi osnov čisti RelatedToPersonId | Decision table ispod |
| RULE-06 | Import ne zaobilazi iste validacije; neispravan red i polje moraju biti prijavljeni | RelatedPersonService.Import, LegalEntityService.Import, LimitService |
| RULE-07 | Brisanje fizičkih zapisa hard-delete tamo gdje servis dopušta; PL provjera zavisnih zapisa. Bez proizvoljnog direktnog SQL brisanja | Delete metode i FK/graph pravila |
| RULE-08 | Različiti autor/verifikator, zajednička aktivna FL/PL uloga i edit permission verifikatora; jednoznačna provenijencija autora | VerificationController, registry services |
| RULE-09 | Period lock blokira nedozvoljene mutacije; pregled ostaje po grantovima | PeriodLockMiddleware, PeriodLockService |
| RULE-10 | DATUM kapitala omogućava trenutni/historijski/as-of prikaz, dopunski kapital ulazi u izvještaje prema mappingu | CapitalService, CapitalHistory |
| RULE-11 | Limit referencira legal entity/klijenta i aktivni tip iz codebooka | LimitService |
| RULE-12 | Snapshot generation je write; download i čitanje policy zasebni; bez odobrenog izvora rezultat nije potvrđen regulatorni izvještaj | ReportService, ReportController |
| RULE-13 | Korisnik i email/username jedinstveni, subject se veže jednom; email promjena ne prevezuje identitet | AppUserService, ApplicationIdentityResolver |
| RULE-14 | Self/last-admin zaštita, transfer pri brisanju uloge prema zavisnostima | UsersMutationBoundary, RoleCatalogService.Transfer |
| RULE-15 | S2: HR obavijest za novo FL ili prestanak osnova povezanosti; primatelji prema aktivnim odgovarajućim grantovima/ulozi | HrRelationshipNotices, NotificationDeliveryWorker |
| RULE-16 | Read in-app nije potvrda mail isporuke; restart ne smije proizvesti nove identične događaje bez razloga | NotificationDispatcher, UserLifecycleNoticeStaging, deliveries |
| RULE-17 | Dropdown poslovne vrijednosti i lokalizacija dolaze iz baze, ne literal lista | CodeListService, RuntimeLocalizationCatalog |
| RULE-18 | Audit poslovnih promjena i operativni log imaju različite svrhe; operativni log bez raw PII/tajni i neprovjerenih vrijednosti | AuditService, SafeRequestLog, middleware |

Decision Table — ImmediateFamilyPolicy (Apply na Create/Update DTO):

| Polje | UZA_PORODICA | Drugi osnov |
|---|---|---|
| IsIdentifiedStaff | false | Pravilo redovnog unosa |
| ConnectedWithBank | true | Pravilo redovnog unosa |
| SpecialRelationshipWithBank | false | Pravilo redovnog unosa |
| SpecialContract | false | Pravilo redovnog unosa |
| MalusClawback | false | Pravilo redovnog unosa |
| DeclarationNoFamilyMembers | true | Pravilo redovnog unosa |
| RelatedToPersonId | Veza prema validaciji | null |

Import mora provjeriti fiksne vrijednosti i prijaviti neslaganje; Excel dropdown nije sigurnosna kontrola. Prazne DA/NE vrijednosti i tačne import kolone provjeravati prema trenutnom templateu i import parseru; nije univerzalno pravilo za sve boolean kolone. Validacije na UI su UX, konačna odluka je API. Statusni model verifikacije, rok važenja i ponovna verifikacija provjeravaju se prema servisima, ne po pretpostavljenoj kalendarskoj politici.

### 06.1 Trenutna validacija i otvoreni HR zahtjevi (22.12.2026)

- Datum do je opciono polje; ako postoji, ne može prethoditi datumu od. FL forma za osnov koji nije UZA_PORODICA trenutno zahtijeva Identifikovani zaposlenik = DA i eksplicitne boolean vrijednosti; porodica koristi gornju fiksnu politiku. Uvoz provodi serverske validacije.
- HR prijedlog (septembar + sastanak 18/21.12): Identifikovani zaposlenik DA/NE, Poseban ugovor i Malus & Clawback DA/NE/prazno; dodati B2/B3/Employee, razdvojiti CEO/Exe i usaglasiti matricu za sve osnove (uključujući NKF, prokuristu i NO). Potrebna potvrda relevantnih jedinica. Postojeći kod za UZA_PORODICA postavlja ConnectedWithBank=true, dok HR matrica predlaže NE; ne mijenjati bez odluke.
- Više osnova povezanosti po licu, nedostajući JMBG i naknadno povezivanje s klijentom, velika izloženost kao automatika (formula/denominator/threshold prema odobrenom zahtjevu), JMBG masking i pravila obavijesti: otvoreno; nije isporučeno kao usaglašen zahtjev. Jedno lice ne duplirati radi workarounda. FBA ID nije broj pasoša.
- Vineto (HR aplikacija): buduća integracija, nije runtime dependency. S HR-om, Borisom i vlasnicima registra dogovoriti source of truth, identitet i šifrarnike, inicijalni/delta feed, status/efektivne datume, porodične veze, duplikate, PII/prava, reconciliation, audit, retry i UAT. Nema usvojenog API ugovora ni potvrđenog datuma isporuke.

## 07. Functional Module Documentation

U svakoj stavci: svrha, UI/akcija, dozvola, servisi i referenca. Precizna polja čine DTO/Data Dictionary u 11/12; stvarni screenshotovi dodaju se nakon UAT potvrde, s anonimiziranim podacima.

| Modul | UI / poslovne funkcije | Servis i zavisnosti / kontrola |
|---|---|---|
| MOD-01 FL | PhysicalPersons: lista, pretraga, detalj, unos/izmjena/brisanje, export/import | RelatedPersonService; FL_*; RULE-01/02/05/07 |
| MOD-02 PL | LegalEntities: porezni/matični/naziv, GCC selector, unos, lista, import/export | LegalEntityService, DataHub; PL_*; RULE-03 |
| MOD-03 Veze | family/relationship tree, izbor postojećeg lica, CRUD članova | RelatedPersonService; FL_*; graph integritet |
| MOD-04 Kapital | Capital: trenutni iznos, dopunski, datum, history/as-of, export | CapitalService/CapitalHistory; KAPITAL_VIEW/EDIT |
| MOD-05 Limiti | Limits: lista/paginacija, klijent/PL, tip, CRUD, as-of/import/export | LimitService, LegalEntityService, codebooks; LIMITI_* |
| MOD-06 Verifikacija | akcija na FL/PL; onemogućena autoru; status i greška | VerificationController; RULE-08, period |
| MOD-07 Izvještaji | Reports: period, generate, daily/monthly, FBA presjeci, client/all/export | ReportService, FinanceMonthlySource; reports read/generate |
| MOD-08 Period | Period: current/status, lock/unlock, zahtjevi, review, dodatni odgovor | PeriodLockService/Workflow; period policies |
| MOD-09 Import/export | FL/PL/limiti Excel, codebooks CSV; template, validacija, downloadable workbook | ClosedXML, DTO i server pravila; import do 10 MB / 5000 redova prema README |
| MOD-10 Šifrarnici | CodeLists: definicije i vrijednosti, filteri, CSV dry-run/partial opcije | CodeListService, CodebookDefinitions, CodebookCsv |
| MOD-11 Korisnici/role | Users, RoleCatalog: pregled, CRUD, aktivacija, grant, transfer/brisi | AppUserService, RoleCatalogService, RoleService |
| MOD-12 Zahtjevi | RoleRequests i MyProfile: opcije, napomena, mine, approve/reject | RoleRequestService, RoleRequestMail |
| MOD-13 Notifikacije | Notifications: in-app pregled i read stanje; poslovni događaji | NotificationDispatcher, HR i lifecycle helpers |
| MOD-14 Email evidencija | API email log i status isporuke; ne tvrditi da postoji zasebna Razor stranica | EmailLogController, HttpApiEmailService; zaštita podataka |
| MOD-15 Audit | Audit: pregled/filter poslovnih izmjena | AuditService; administrativni policy |
| MOD-16 Lokalizacija | izbor jezika, LANGUAGES/LANGUAGE_PACKS preko šifrarnika | RuntimeLocalizationCatalog, RBI.Localization; BS/EN/DE test fixtures |
| MOD-17 Release notes | ReleaseNotes: verzija, commit lista, komentar i historija deploymenta | TrackedReleaseService; IT/admin edit |
| MOD-18 Reference | PL/customer/GCC i limit lookup | BankReferenceController, ReferenceDataController, SQL read-only |
| MOD-19 Guide/profil | Home, Guide, MyProfile: navigacija, help, profil | ApplicationIdentityResolver, lokalizacija; FR-20 |

Excel: export koristi Amalia, naslov iznad zaglavlja, codebook kodove, hidden dropdown worksheet, najmanje 5000 data redova; limit/registry import podržava novi naslov i historijski format jednog header reda. Capital export uključuje historiju. Sensitivity label korisnik primjenjuje prema bankarskoj politici. Download novog templatea nakon promjene generatora. CSV dry-run/partial import nije isto što i pravila registry XLSX importa.

## 08. Non-Functional Requirements

| NFR | Zahtjev / provjerljiv kriterij | Status |
|---|---|---|
| NFR-01 Security | Sve zaštićene operacije zahtijevaju validan identitet, grant i TLS izvan lokalnog rada | Kod + UAT provjera |
| NFR-02 Privacy | Nema tokena, lozinki, raw request patha, mail primatelja/subjecta niti registra PII u operativnim logovima | Kod/CodeQL, pregled svih sinks |
| NFR-03 Integrity | Constraints, graph, konkurentnost, audit, migracije i reconciliation | SQL rehearsal obavezan |
| NFR-04 Performance | Paginacija i razumni deadline; 15 s default, 30 s Reports, 180 s InternalMonthlyReports (portal deadline; SQL command timeout mjesečnog izvora 90 s) | Cilj odziva, throughput, p95 TBD |
| NFR-05 Availability | Process liveness i DB/schema readiness, zaseban E2E gateway/SSO probe | SLA/SLO TBD |
| NFR-06 Scalability | Jedan IIS worker po okruženju; scale-out traži shared store i affinity | Potvrđeni topology, capacity TBD |
| NFR-07 Reliability | Greške izvora i mail backlog vidljivi; bez tihog prikaza lažnih rezultata | Failure testovi TBD |
| NFR-08 Maintainability | Layering, typed clients, DI, dokumentovan API, testovi, CodeQL | Review po releaseu |
| NFR-09 Usability | RBI komponente, pretraga, validacija, jezik, keyboard/mobile test | UX/UAT potvrda |
| NFR-10 Compatibility | .NET 10, SQL Server, podržani browseri i XLSX/CSV | Browser/SQL verzije potvrditi |
| NFR-11 Recoverability | DBA backup/restore i provjeren rollback; ne ponavljati prohibited procedure | RPO/RTO i učestalost TBD |
| NFR-12 Observability | Safe correlation/trace, structured logs, readiness, metrics i alerts | Monitoring owner/threshold TBD |
| NFR-13 Localization | DB-only aktivni jezici, fallback samo DB default/ključ; refresh cache | Test BS/EN/DE |
| NFR-14 Portability | UAT/PROD odvojena konfiguracija, isti source baseline, bez tajni u Git | Publish inspection |

NFR metrike mjeriti u realnom gateway okruženju na reprezentativnim, odobrenim podacima. Ne povećavati timeout/payload bez odobrenja. Standardi kvaliteta ne određuju interni SLA.

## 09. Solution Architecture — HLD

Stakeholder concerns: business (integritet/izvještaji), security (identity/trust), developer (modularity), DBA (schema/migration), infra (hosting/availability), QA (testability), support (diagnostika). Viewpoints: context, containers, components, runtime, deployment i data.

```mermaid
flowchart LR
 User[Poslovni korisnik / corporate browser] -->|HTTPS / SignalR| Portal[IIS Blazor Server portal]
 User <-->|SPNEGO i centralni SSO| KC[Keycloak]
 Portal <-->|OIDC code + PKCE| KC
 Portal -->|HTTPS Bearer| GW[3scale APIcast]
 GW -->|API rute i Bearer| API[OCP ASP.NET Core API]
 API -->|EF Core / SQL| DB[(RelatedPartiesRegDB)]
 API -->|Read-only SQL| DH[(DataHub)]
 API -->|Read-only SQL| FIN[(Finance source)]
 API -->|HTTP HTML email| MAIL[Centralni mail servis]
```

**Ispravka ranijeg okvirnog plana:** stvarni transport aplikacije je HTTP email servis (HttpApiEmailService), ne direktni SMTP klijent; SMTP može postojati iza servisa, ali nije dokazano. Browser ne šalje bearer direktno API-u, SQL nije dostupan portalu. Keycloak SSO keytab je centralan, ne u IIS ZIP-u. Granice povjerenja: korisnički browser / IIS host / IAM / gateway+OCP / SQL i vanjski izvori. Svaka granica ima odgovarajući TLS, identitet/prava i safe logging.

```mermaid
flowchart TD
 subgraph Portal
 Razor[Razor pages / RBI DesignSystem] --> Clients[Typed API clients]
 Auth[RBI.Authentication / session] --> Clients
 Loc[RBI.Localization] --> Razor
 Perm[RBI.Authorization] --> Razor
 end
 Clients --> Gateway[3scale]
 subgraph Backend
 C[Controllers / filters / middleware] --> B[Business services]
 B --> V[Validators / policies]
 B --> EF[EF Core / DTO mapping]
 Worker[Hosted services] --> B
 end
 Gateway --> C
 EF --> SQL[(SQL)]
```

```mermaid
sequenceDiagram
 participant Browser
 participant IIS
 participant KC as Keycloak
 participant GW as 3scale
 participant API
 participant DB
 Browser->>IIS: GET /app
 IIS-->>Browser: OIDC redirect
 Browser->>KC: SSO / SPNEGO ako ticket i politika dopuštaju
 KC-->>Browser: Authorization code
 Browser->>IIS: /signin-oidc
 IIS->>KC: Code exchange + PKCE
 KC-->>IIS: Tokens
 IIS-->>Browser: Secure HttpOnly cookie
 IIS->>GW: Bearer + relative API route
 GW->>API: Forward header / rewritten path
 API->>DB: Resolve identity + current grants / operation
 DB-->>API: Data
 API-->>GW: JSON / file / ProblemDetails
 GW-->>IIS: Response
 IIS-->>Browser: Render via SignalR
```

Deployment: browser → user-facing HTTPS IIS UAT/PROD (odvojena app-pool identity, 1 worker); gateway unutar OCP test/prod; backend container → SQL/database, DataHub, finance, mail. Local Development može zvati localhost:5000. Architecture principles: separation of concerns, server authority, least privilege, configuration not secrets, compatibility with bank delivery, no application stored procedures, incremental migrations and evidence-driven release.

## 10. Technical Design — LLD

Backend: .NET 10 ASP.NET Core controllers, DI, BL interfaces/services, DL entiteti/DTO/persistence, EF Core SQL Server, Mapster, ClosedXML, Serilog, Prometheus, non-production Swagger. Program i IoC extensions konfigurišu env, DB, authentication, controller/localization, exceptions, forwarding, CORS, security, logging, metrics i health. Middleware period lock primjenjuje se na relevantne mutacije; GlobalExceptionHandler serializira safe ProblemDetails. Production nema automatski schema creation. DTO nije entitet; web input mora proći server-side validaciju. Transactions i audit concurrency ne smiju se ukloniti radi optimizacije. Scoped poslovni servisi rade u request scope; konkretne registracije su autoritet (inventory na kraju).

Frontend: Blazor Interactive Server, scoped circuit state, Razor components, RBI.DesignSystem, RBI.Hosting, RBI.ApiCore, RBI.Authentication, RBI.Authorization, RBI.Forms, RBI.Localization kao ProjectReference iz Platform. Source revizija i notice u Platform/SOURCE.md i SOURCE-MANIFEST.json. 15 typed clients; relative routes, culture, correlation, scoped bearer; redirects/upstream cookies disabled. Profile reads coalesce samo overlapping, completed refresh; pack cache 2 min freshness, 30 s retry. JS interop failure kod zatvorene SignalR circuit zaseban je lifecycle slučaj; ne maskirati stvarni API problem. Safe fallback: ne pozivati zaštićenu lokalizaciju prije autentikacije.

| Servis/familija | Odgovornost / zavisnost ili boundary |
|---|---|
| RelatedPersonService (+Import), ImmediateFamilyPolicy | FL, veze, validation/import, DB/audit/HR |
| LegalEntityService (+Import), SqlBankReferenceSource | PL, lookup, DataHub i GCC, dependent limits |
| LimitService | CRUD i vremenski presjek, legal link, codebook |
| CapitalService, CapitalHistory | Kapital/as-of/history, workbook |
| ReportService (+Fba, Finrep, Workbooks), SqlFinanceMonthlySource | Snapshot, calculation, source provenance, Excel |
| AppUserService (+Mutations), UsersMutationBoundary, RoleService | Active identity, uniqueness, admin zaštite |
| RoleCatalogService (+Transfer), AdministrationGrants | Dinamički permissions, transfer/delete |
| RoleRequestService, RoleRequestMail | Zahtjev, odluka i notices |
| PeriodLockService, PeriodWorkflow, PeriodLockRepository, UnlockRequestRepository | Period status, workflow, concurrency |
| CodeListService, CodebookDefinitions, CodebookCsv | DB opcije, definicije, CSV |
| RuntimeLocalizationCatalog, BackendLocalizationFilter | DB packs, cache i jezik greške |
| AuditService, BusinessAudit | Poslovna evidencija i actor |
| NotificationDispatcher, UserAccountNotices, HrRelationshipNotices, UserLifecycleNoticeStaging | Događaji, red i lifecycle SQL batch |
| HttpApiEmailService, EmailSettings | HTTP mail i konfiguracija; ne logirati recipient/subject/body |
| TrackedReleaseService | Versions, commit list, commentary and persisted deployment history |
| ApplicationIdentityResolver, RoleClaimsTransformation | Centralni SSO identitet, automatsko povezivanje prema AD username i DB grant |

Background: AutoLockHostedService 08:00 last working day server local; NotificationDeliveryWorker 30 s staging, queued channels, expired relationships, backlog metrics, delivery nastavlja ako staging padne; DeploymentReleaseWorker opcionalni compressed base64 JSON payload, env validation i transient retry. Ne mijenjati staging/delivery idempotency bez regression; testirati crash/restart između slanja i DB potvrde, ne obećavati exactly-once preko externog HTTP servisa.

## 11. Database & Data Architecture

### 11.1 Conceptual / logical model

Centralni SQL Server, naziv RelatedPartiesRegDB prema S2. Razdvojeni domaini Registry (FL/PL/veze), Identity (users/roles/permissions/requests), Reference (codebooks), Controls (period/verification/audit), Finance (capital, limits, reports), Notification/Release. Legacy model ima fizička lica i porodicu; novi normalized model razdvaja INDIVIDUALS, RELATED_PARTY_LINKS i REGISTRY_MIGRATION_MAP uz legal identity reference. Normalized mode nije automatski aktivan.

```mermaid
erDiagram
 APP_USER ||--o{ USER_ROLE : assigned
 ROLE ||--o{ USER_ROLE : includes
 ROLE ||--o{ ROLE_PERMISSION : grants
 PERMISSION ||--o{ ROLE_PERMISSION : referenced
 ROLE_REQUEST ||--o{ REQUESTED_ROLE : requests
 CODELIST_DEFINITION ||--o{ CODELIST_VALUE : defines
 INDIVIDUAL ||--o{ RELATED_PARTY_LINK : participates
 LEGAL_ENTITY ||--o{ LIMIT : references
 NOTIFICATION ||--o{ NOTIFICATION_DELIVERY : delivery
```

Ovo je konceptualni prikaz; FKs, stvarne SQL nazive, nullability i cardinality čitati iz fizičkog inventara niže (ne pretpostavljati da svaki koncept ima FK).

### 11.2 Persistence i CRUD

| Kontekst | Namjena |
|---|---|
| ConnectedPartiesDbContext | Glavna historijska EF migration schema |
| RegistryMigrationContext | Izolirani normalized migration context, __RegistryMigrationHistory |
| RegistryReadContext | Read-only parity tool, ne production DI |
| RegistryCompatibilityDbContext | Preusmjerava registry CRUD na compatibility views/triggers kad UseNormalizedRegistry=true |

| Modul | Create/Read/Update/Delete (logički) | Dodatno |
|---|---|---|
| FL/veze | C/R/U/D | graph, sequences, audit |
| PL | C/R/U/D | zavisni zapisi; read DataHub |
| Limiti | C/R/U/D | odgovarajući PL i codebook |
| Kapital | C/R/U putem poslovnog servisa | history/as-of, ne pretpostavljati DELETE endpoint |
| Reports | C/R | snapshot persistence, export |
| Users/Roles/Requests | C/R/U/D gdje operacija postoji | transfer, approval, grant |
| Codebooks | C/R/U/D po policy | localization cache |
| Period | C/R/U | state change/requests |
| Audit | C/R | ne generički U/D; retention politika TBD |
| Notifications | C/R/U | staged event/receipt cleanup, delivery; retention TBD |

### 11.3 Database design i migracija

Model Snapshot i runtime EF mappings su source sa svim SQL tipovima, precision, default, indeksima, FK i unique constraints; automatski inventar u 11.4. SQL artifacts u DBScripts/changes su reviewed delivery, ne startup DDL. Data dictionary uključuje poslovno značenje domena gore; detaljna klasifikacija svake kolone, retention i izvor zahtijevaju Data Owner potvrdu. Tretirati registry identifiers, personal identity, email, actors, audit old/new payload, report exposure kao potencijalno povjerljive. ID/sequence/technical status nisu sami po sebi odobreni za public export.

Migracija December 2026: 20261215160000_AddRegistrySchema → 20261215161000_AddRegistryCompatibility → 20261215163000_OptimizeRegistryWrites. Rehearsal i cutover scripts: 20261215-registry-additive-rehearsal.sql, 20261215-registry-complete-cutover.sql, 20261215-registry-ef-migration-payload.sql, 20261216-registry-cleanup-preflight.sql. Mapiranje se čuva u migration map, sačuvati stare ID references i sequence range. Prije cutover: backup/restore rehearsal, stop legacy writers, provjeriti oba migration history, counts, vrijednosti, veze, duplicates, graph, sequence i grants; tek poslije readiness uključiti Database:UseNormalizedRegistry. Ne izvršavati ekvivalentan EF i standalone script dvaput. Legacy frozen, ne drop bez provjere eksternih potrošača, business/DBA odobrenja. Preflight nije odobrenje za brisanje.

**No stored procedures:** 20261217100000_RemoveUserNoticeStoredProcedures (main) i 20261217101000_RemoveRegistryGraphProcedure (registry) uklanjaju app procedure. Lifecycle staging direktni backend SQL batch, graph checks inline trigger; built-in sys.sp_getapplock postoji za transakcijsku konkurentnost i nije vlastita procedura. Nema broad EXECUTE/DDL; runtime approved SELECT/INSERT/UPDATE/DELETE na potrebnim tabelama/viewovima i sequence UPDATE, posebno NotificationsIdSequence, direct notice events/receipts i delivery inserts. Stop old binaries prije migracije; legacy-only main ili standalone MainOnly; normalized oba konteksta redom. Forward-only policy change: rollback ne vraća zabranjene procedure. DBA izvršava read-only provjeru sys.procedures gdje is_ms_shipped=0 i readiness te effective grants. Ne izvršavati SQL iz ove dokumentacije na shared bazi bez change procesa.

### 11.4 Physical Data Dictionary (code-derived)

Inventar generisan iz dva EF snapshot-a (ne introspekcija live DB). Tip, nullability (CLR/IsRequired), eksplicitni default i kolona su source metadata. Tabele, FK, indeksi i ključevi slijede EF model; viewovi/triggers i SQL-only objekti dodatno se čitaju iz migracijskih SQL resursa. Business meaning tehničkih naziva nije zamjena za odobren data dictionary.

#### ConnectedPartiesDbContextModelSnapshot

**AUDIT_LOGS** — `AuditLog`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `Action` / `ACTION` | nvarchar(50) | ne | — |
| `NewValues` / `NEW_VALUES` | nvarchar(max) | da | — |
| `OldValues` / `OLD_VALUES` | nvarchar(max) | da | — |
| `TableName` / `TABLE_NAME` | nvarchar(100) | ne | — |
| `Timestamp` / `TIMESTAMP` | datetime2 | ne | — |
| `Username` / `USER` | nvarchar(100) | ne | — |

PK: `"Id"`. Indeksi: `"TableName"`; `"Timestamp"`; `"Username"`; `"Timestamp", "Id").IsDescending(true, true) .HasDatabaseName("IX_AUDIT_LOGS_TimestampId"`.

**REQUESTED_ROLE** — `RequestedRole`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `RequestId` / `REQUEST_ID` | bigint | ne | — |
| `RoleId` / `ROLE_ID` | bigint | ne | — |

PK: `"Id"`. Indeksi: `"RoleId"`; `"RequestId", "RoleId") .IsUnique()`.

**ROLE_REQUESTS** — `RoleRequest`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `ClientRequestId` / `CLIENT_REQUEST_ID` | uniqueidentifier | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `DecisionId` / `DECISION_ID` | uniqueidentifier | da | — |
| `DecisionNote` / `DECISION_NOTE` | nvarchar(1000) | da | — |
| `Email` / `EMAIL` | nvarchar(200) | ne | — |
| `FirstName` / `FIRST_NAME` | nvarchar(100) | ne | — |
| `LastName` / `LAST_NAME` | nvarchar(100) | ne | — |
| `Note` / `NOTE` | nvarchar(1000) | da | — |
| `ProcessedAt` / `PROCESSED_AT` | datetime2 | da | — |
| `ProcessedBy` / `PROCESSED_BY` | nvarchar(100) | da | — |
| `Purpose` / `PURPOSE` | nvarchar(16) | ne | — |
| `RequesterSubject` / `REQUESTER_SUBJECT` | nvarchar(100) | ne | — |
| `Status` / `STATUS` | nvarchar(16) | ne | — |
| `Username` / `USERNAME` | nvarchar(100) | ne | — |
| `Version` / `VERSION` | int | ne | concurrency |

PK: `"Id"`. Indeksi: `"RequesterSubject") .IsUnique() .HasFilter("[STATUS] = N'pending'"`; `"RequesterSubject", "ClientRequestId") .IsUnique()`; `"Status", "CreatedAt"`.

**LEGAL_ENTITIES** — `LegalEntity`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `BasisOfConnection` / `BASIS_OF_CONNECTION` | nvarchar(100) | ne | — |
| `ConnectedWithBank` / `CONNECTED_WITH_BANK` | bit | da | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `DateFrom` / `DATE_FROM` | datetime2 | da | — |
| `DateTo` / `DATE_TO` | datetime2 | da | — |
| `FbaId` / `FBA_ID` | nvarchar(50) | da | — |
| `GccName` / `GCC_NAME` | nvarchar(200) | da | — |
| `GccNumber` / `GCC_NUMBER` | nvarchar(50) | da | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `IsLargeExposure` / `IS_LARGE_EXPOSURE` | bit | da | — |
| `IsResident` / `IS_RESIDENT` | bit | ne | — |
| `Matbroj` / `BANK_CUSTOMER_NUMBER` | nvarchar(50) | da | — |
| `MaticniBroj` / `REGISTRATION_NUMBER` | nvarchar(50) | da | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `Name` / `NAME` | nvarchar(200) | ne | — |
| `Status` / `STATUS` | nvarchar(50) | ne | — |
| `TaxNumber` / `TAX_NUMBER` | nvarchar(13) | da | — |
| `VerifiedAt` / `VERIFIED_AT` | datetime2 | da | — |
| `VerifiedBy` / `VERIFIED_BY` | nvarchar(100) | da | — |

PK: `"Id"`. Indeksi: `"FbaId") .IsUnique() .HasFilter("\"FBA_ID\" IS NOT NULL"`; `"IsResident"`; `"Status"`; `"TaxNumber") .IsUnique() .HasFilter("\"TAX_NUMBER\" IS NOT NULL"`; `"IsActive", "CreatedAt", "Id").IsDescending(false, true, false) .HasDatabaseName("IX_LEGAL_ENTITIES_IsActiveCreatedAtId"`.

**LIMITS** — `Limit`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | int | ne | generated on add |
| `Id` / `Id` | int | ne | — |
| `CapitalId` / `CAPITAL_ID` | bigint | da | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `Komentar` / `COMMENT` | nvarchar(1000) | da | — |
| `LegalEntityId` / `LEGAL_ENTITY_ID` | bigint | ne | — |
| `MaksimalnaOcekivanaUtilizacija` / `MAXIMUM_EXPECTED_UTILIZATION` | decimal(18,2) | da | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | — |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `OdobreniLimit` / `APPROVED_LIMIT` | decimal(18,2) | da | — |
| `RokOcekivaneUtilizacije` / `EXPECTED_UTILIZATION_DATE` | datetime2 | da | — |
| `TipLimita` / `LIMIT_TYPE` | nvarchar(100) | ne | — |

PK: `"Id"`. Indeksi: `"CapitalId"`; `"LegalEntityId"`; `"TipLimita"`.

**NOTIFICATIONS** — `ApplicationNotification`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `BodyKey` / `BODY_KEY` | nvarchar(200) | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `EventKey` / `EVENT_KEY` | nvarchar(200) | ne | — |
| `ParametersJson` / `PARAMETERS_JSON` | nvarchar(max) | ne | — |
| `ReadAt` / `READ_AT` | datetime2 | da | — |
| `RecipientApplicationUserId` / `RECIPIENT_APP_USER_ID` | bigint | da | — |
| `RecipientEmail` / `RECIPIENT_EMAIL` | nvarchar(200) | ne | — |
| `RecipientSubject` / `RECIPIENT_SUBJECT` | nvarchar(100) | ne | — |
| `Route` / `ROUTE` | nvarchar(200) | ne | — |
| `TitleKey` / `TITLE_KEY` | nvarchar(200) | ne | — |

PK: `"Id"`. Indeksi: `"RecipientApplicationUserId", "CreatedAt") .HasDatabaseName("IX_NOTIFICATIONS_APP_USER_CREATED_AT"`; `"RecipientSubject", "CreatedAt"`; `"RecipientSubject", "EventKey") .IsUnique()`.

**NOTIFICATION_DELIVERIES** — `NotificationDelivery`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `Attempts` / `ATTEMPTS` | int | ne | — |
| `DeliveredAt` / `DELIVERED_AT` | datetime2 | da | — |
| `FailureCode` / `FAILURE_CODE` | nvarchar(100) | da | — |
| `LeaseId` / `LEASE_ID` | uniqueidentifier | da | — |
| `LeaseUntil` / `LEASE_UNTIL` | datetime2 | da | — |
| `NextAttemptAt` / `NEXT_ATTEMPT_AT` | datetime2 | ne | — |
| `NotificationId` / `NOTIFICATION_ID` | bigint | ne | — |

PK: `"Id"`. Indeksi: `"NotificationId") .IsUnique()`; `"DeliveredAt", "NextAttemptAt"`.

**TRACKED_RELEASES** — `TrackedRelease`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `Comment` / `COMMENT` | nvarchar(max) | ne | — |
| `CommitCount` / `COMMIT_COUNT` | int | ne | — |
| `CommitsJson` / `COMMITS_JSON` | nvarchar(max) | ne | — |
| `CreatedAt` / `CREATED_AT` | datetimeoffset | ne | — |
| `Environment` / `ENVIRONMENT` | nvarchar(4) | ne | — |
| `Head` / `HEAD` | nvarchar(40) | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetimeoffset | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(200) | da | — |
| `PreviousHead` / `PREVIOUS_HEAD` | nvarchar(40) | da | — |
| `Version` / `VERSION` | nvarchar(50) | ne | — |

PK: `"Id"`. Indeksi: `"Environment", "Version") .IsUnique()`; `"Environment", "CreatedAt", "Id"`.

**PERIOD_LOCKS** — `PeriodLock`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `IsLocked` / `IS_LOCKED` | bit | ne | — |
| `LockedAt` / `LOCKED_AT` | datetime2 | da | — |
| `LockedBy` / `LOCKED_BY` | nvarchar(100) | da | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `Month` / `MONTH` | int | ne | — |
| `UnlockedAt` / `UNLOCKED_AT` | datetime2 | da | — |
| `UnlockedBy` / `UNLOCKED_BY` | nvarchar(100) | da | — |
| `Year` / `YEAR` | int | ne | — |

PK: `"Id"`. Indeksi: `"Year", "Month") .IsUnique()`.

**UNLOCK_REQUESTS** — `UnlockRequest`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `AdminNote` / `ADMIN_NOTE` | nvarchar(1000) | da | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `Month` / `MONTH` | int | ne | — |
| `ParentRequestId` / `PARENT_REQUEST_ID` | bigint | da | — |
| `ProcessedAt` / `PROCESSED_AT` | datetime2 | da | — |
| `ProcessedBy` / `PROCESSED_BY` | nvarchar(100) | da | — |
| `Reason` / `REASON` | nvarchar(500) | ne | — |
| `RequestedBy` / `REQUESTED_BY` | nvarchar(100) | ne | — |
| `RequestedByEmail` / `REQUESTED_BY_EMAIL` | nvarchar(200) | ne | — |
| `RequestedBySubject` / `REQUESTED_BY_SUBJECT` | nvarchar(100) | da | — |
| `Status` / `STATUS` | nvarchar(20) | ne | — |
| `Year` / `YEAR` | int | ne | — |

PK: `"Id"`. Indeksi: `"ParentRequestId") .IsUnique() .HasFilter("[PARENT_REQUEST_ID] IS NOT NULL"`; `"RequestedBySubject"`; `"Status"`; `"Year", "Month"`.

**FAMILY_MEMBERS** — `FamilyMember`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `FBAId` / `FBA_ID` | nvarchar(50) | da | — |
| `FirstName` / `FIRST_NAME` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `JMBG` / `JMBG` | nvarchar(13) | da | — |
| `LastName` / `LAST_NAME` | nvarchar(100) | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | — |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `ParentFamilyMemberId` / `PARENT_FAMILY_MEMBER_ID` | bigint | da | — |
| `PassportNumber` / `PASSPORT_NUMBER` | nvarchar(50) | da | — |
| `RelatedPersonId` / `RELATED_PERSON_ID` | bigint | ne | — |
| `Residency` / `RESIDENCY` | nvarchar(20) | ne | — |

PK: `"Id"`. Indeksi: `"JMBG"`; `"ParentFamilyMemberId"`; `"RelatedPersonId"`.

**RELATED_PERSONS** — `RelatedPerson`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `ConnectedWithBank` / `CONNECTED_WITH_BANK` | bit | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `DateFrom` / `DATE_FROM` | datetime2 | da | — |
| `DateTo` / `DATE_TO` | datetime2 | da | — |
| `DeclarationNoFamilyMembers` / `DECLARATION_NO_FAMILY_MEMBERS` | bit | ne | — |
| `FBAId` / `FBA_ID` | nvarchar(50) | da | — |
| `FirstName` / `FIRST_NAME` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `IsIdentifiedStaff` / `IS_IDENTIFIED_STAFF` | bit | ne | — |
| `HrExpiryNotifiedFor` / `HR_EXPIRY_NOTIFIED_FOR` | datetime2 | da | concurrency |
| `JMBG` / `JMBG` | nvarchar(13) | da | — |
| `LastName` / `LAST_NAME` | nvarchar(100) | ne | — |
| `MalusClawback` / `MALUS_CLAWBACK` | bit | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `PassportNumber` / `PASSPORT_NUMBER` | nvarchar(50) | da | — |
| `RelatedToPersonId` / `RELATED_TO_PERSON_ID` | bigint | da | — |
| `RelationBasis` / `RELATION_BASIS` | nvarchar(500) | da | — |
| `Residency` / `RESIDENCY` | nvarchar(20) | ne | — |
| `SpecialContract` / `SPECIAL_CONTRACT` | bit | ne | — |
| `SpecialRelationBasis` / `SPECIAL_RELATION_BASIS` | nvarchar(500) | da | — |
| `SpecialRelationshipWithBank` / `SPECIAL_RELATIONSHIP_WITH_BANK` | bit | ne | — |
| `Status` / `STATUS` | nvarchar(20) | ne | — |
| `VerifiedAt` / `VERIFIED_AT` | datetime2 | da | — |
| `VerifiedBy` / `VERIFIED_BY` | nvarchar(100) | da | — |

PK: `"Id"`. Indeksi: `"FBAId") .IsUnique() .HasFilter("[IS_ACTIVE] = 1 AND [FBA_ID] IS NOT NULL"`; `"JMBG") .IsUnique() .HasFilter("[IS_ACTIVE] = 1 AND [JMBG] IS NOT NULL"`; `"PassportNumber") .IsUnique() .HasFilter("[IS_ACTIVE] = 1 AND [PASSPORT_NUMBER] IS NOT NULL"`; `"RelatedToPersonId"`; `"Status"`; `"IsActive", "LastName", "FirstName", "Id") .HasDatabaseName("IX_RELATED_PERSONS_IsActiveLastNameFirstNameId"`; `"IsActive", "DateTo") .HasDatabaseName("IX_RELATED_PERSONS_HR_EXPIRY"`.

**CAPITALS** — `Capital`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `CapitalDate` / `VALID_FROM` | date | ne | — |
| `CoreCapital` / `CORE_CAPITAL` | decimal(18,2) | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | — |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `RegulatoryCapital` / `REGULATORY_CAPITAL` | decimal(18,2) | ne | — |
| `SupplementaryCapital` / `SUPPLEMENTARY_CAPITAL` | decimal(18,2) | ne | — |
| `ValidTill` / `VALID_TILL` | date | ne | — |

PK: `"Id"`. Indeksi: `"IsActive") .IsUnique() .HasFilter("[IS_ACTIVE] = 1"`; `"CapitalDate", "ValidTill"`.

**REPORTS** — `Report`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `ClientsWithBreachedLimit` / `CLIENTS_WITH_BREACHED_LIMIT` | int | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `DataSnapshot` / `DATA_SNAPSHOT` | nvarchar(max) | da | — |
| `DataSource` / `DATA_SOURCE` | nvarchar(100) | da | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `ReportDate` / `REPORT_DATE` | datetime2 | ne | — |
| `ReportType` / `REPORT_TYPE` | nvarchar(10) | ne | — |
| `TotalClients` / `TOTAL_CLIENTS` | int | ne | — |
| `TotalExposure` / `TOTAL_EXPOSURE` | decimal(18,2) | ne | — |

PK: `"Id"`. Indeksi: `"ReportDate"`; `"ReportType"`; `"ReportType", "ReportDate"`; `"ReportType", "IsActive", "ReportDate", "CreatedAt", "Id").IsDescending(false, false, true, true, false) .HasDatabaseName("IX_REPORTS_ReportTypeIsActiveReportDateCreatedAtId"`.

**PERMISSIONS** — `Permission`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `Code` / `CODE` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `Module` / `MODULE` | nvarchar(50) | ne | — |

PK: `"Id"), false`. Indeksi: `"Code") .IsUnique()`; `"Module", "Code") .IsUnique() .HasDatabaseName("IX_PERMISSIONS_MODULE_CODE")`.

**ROLES** — `Role`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(max) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(max) | da | — |
| `Name` / `NAME` | nvarchar(100) | ne | — |

PK: `"Id"`. Indeksi: `"Name") .IsUnique()`.

**ROLE_PERMISSIONS** — `RolePermission`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `PermissionId` / `PERMISSION_ID` | bigint | ne | — |
| `RoleId` / `ROLE_ID` | bigint | ne | — |

PK: `"Id"`. Indeksi: `"PermissionId"`; `"RoleId", "PermissionId") .IsUnique()`.

**USER_ROLES** — `UserRole`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(max) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | — |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `RoleId` / `ROLE_ID` | bigint | ne | — |
| `UserId` / `USER_ID` | bigint | ne | — |

PK: `"Id"`. Indeksi: `"RoleId"`; `"UserId", "RoleId") .IsUnique()`.

**CODELIST_VALUES** — `CodeList`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `ID` / `ID` | int | ne | generated on add |
| `ID` / `ID` | int | ne | — |
| `Aktivan` / `IS_ACTIVE` | bit | ne | — |
| `Slot1` / `ID1` | bit | da | — |
| `DefinitionId` / `DEFINITION_ID` | bigint | ne | — |
| `IzmijenioKorisnik` / `MODIFIED_BY` | varchar(100) | da | — |
| `IzmijenjenDatum` / `MODIFIED_AT` | datetime2 | da | — |
| `Kod` / `ID15` | nvarchar(100) | da | — |
| `KreiranDatum` / `CREATED_AT` | datetime2 | ne | — |
| `KreiraoKorisnik` / `CREATED_BY` | varchar(100) | ne | — |
| `Naziv` / `ID17` | nvarchar(4000) | da | — |
| `Opis` / `ID18` | nvarchar(4000) | da | — |
| `Slot10` / `ID10` | date | da | — |
| `Slot11` / `ID11` | datetime2 | da | — |
| `Slot2` / `ID2` | bit | da | — |
| `Slot3` / `ID3` | int | da | — |
| `Slot4` / `ID4` | int | da | — |
| `Slot5` / `ID5` | int | da | — |
| `Slot6` / `ID6` | decimal(18,2) | da | — |
| `Slot7` / `ID7` | decimal(18,2) | da | — |
| `Slot8` / `ID8` | decimal(19,6) | da | — |
| `Slot9` / `ID9` | date | da | — |

PK: `"ID"`. Indeksi: `"DefinitionId"`.

**CODELIST_DEFINITIONS** — `CodeListDefinition`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `ColumnDescription1` / `COLUMN_DESCRIPTION_1` | nvarchar(4000) | da | — |
| `ColumnDescription10` / `COLUMN_DESCRIPTION_10` | nvarchar(4000) | da | — |
| `ColumnDescription11` / `COLUMN_DESCRIPTION_11` | nvarchar(4000) | da | — |
| `ColumnDescription12` / `COLUMN_DESCRIPTION_12` | nvarchar(4000) | da | — |
| `ColumnDescription13` / `COLUMN_DESCRIPTION_13` | nvarchar(4000) | da | — |
| `ColumnDescription14` / `COLUMN_DESCRIPTION_14` | nvarchar(4000) | da | — |
| `ColumnDescription15` / `COLUMN_DESCRIPTION_15` | nvarchar(4000) | da | — |
| `ColumnDescription16` / `COLUMN_DESCRIPTION_16` | nvarchar(4000) | da | — |
| `ColumnDescription17` / `COLUMN_DESCRIPTION_17` | nvarchar(4000) | da | — |
| `ColumnDescription18` / `COLUMN_DESCRIPTION_18` | nvarchar(4000) | da | — |
| `ColumnDescription19` / `COLUMN_DESCRIPTION_19` | nvarchar(4000) | da | — |
| `ColumnDescription2` / `COLUMN_DESCRIPTION_2` | nvarchar(4000) | da | — |
| `ColumnDescription20` / `COLUMN_DESCRIPTION_20` | nvarchar(4000) | da | — |
| `ColumnDescription3` / `COLUMN_DESCRIPTION_3` | nvarchar(4000) | da | — |
| `ColumnDescription4` / `COLUMN_DESCRIPTION_4` | nvarchar(4000) | da | — |
| `ColumnDescription5` / `COLUMN_DESCRIPTION_5` | nvarchar(4000) | da | — |
| `ColumnDescription6` / `COLUMN_DESCRIPTION_6` | nvarchar(4000) | da | — |
| `ColumnDescription7` / `COLUMN_DESCRIPTION_7` | nvarchar(4000) | da | — |
| `ColumnDescription8` / `COLUMN_DESCRIPTION_8` | nvarchar(4000) | da | — |
| `ColumnDescription9` / `COLUMN_DESCRIPTION_9` | nvarchar(4000) | da | — |
| `ColumnName1` / `COLUMN_NAME_1` | nvarchar(128) | da | — |
| `ColumnName10` / `COLUMN_NAME_10` | nvarchar(128) | da | — |
| `ColumnName11` / `COLUMN_NAME_11` | nvarchar(128) | da | — |
| `ColumnName12` / `COLUMN_NAME_12` | nvarchar(128) | da | — |
| `ColumnName13` / `COLUMN_NAME_13` | nvarchar(128) | da | — |
| `ColumnName14` / `COLUMN_NAME_14` | nvarchar(128) | da | — |
| `ColumnName15` / `COLUMN_NAME_15` | nvarchar(128) | da | — |
| `ColumnName16` / `COLUMN_NAME_16` | nvarchar(128) | da | — |
| `ColumnName17` / `COLUMN_NAME_17` | nvarchar(128) | da | — |
| `ColumnName18` / `COLUMN_NAME_18` | nvarchar(128) | da | — |
| `ColumnName19` / `COLUMN_NAME_19` | nvarchar(128) | da | — |
| `ColumnName2` / `COLUMN_NAME_2` | nvarchar(128) | da | — |
| `ColumnName20` / `COLUMN_NAME_20` | nvarchar(128) | da | — |
| `ColumnName3` / `COLUMN_NAME_3` | nvarchar(128) | da | — |
| `ColumnName4` / `COLUMN_NAME_4` | nvarchar(128) | da | — |
| `ColumnName5` / `COLUMN_NAME_5` | nvarchar(128) | da | — |
| `ColumnName6` / `COLUMN_NAME_6` | nvarchar(128) | da | — |
| `ColumnName7` / `COLUMN_NAME_7` | nvarchar(128) | da | — |
| `ColumnName8` / `COLUMN_NAME_8` | nvarchar(128) | da | — |
| `ColumnName9` / `COLUMN_NAME_9` | nvarchar(128) | da | — |
| `ColumnPosition1` / `COLUMN_POSITION_1` | int | da | — |
| `ColumnPosition10` / `COLUMN_POSITION_10` | int | da | — |
| `ColumnPosition11` / `COLUMN_POSITION_11` | int | da | — |
| `ColumnPosition12` / `COLUMN_POSITION_12` | int | da | — |
| `ColumnPosition13` / `COLUMN_POSITION_13` | int | da | — |
| `ColumnPosition14` / `COLUMN_POSITION_14` | int | da | — |
| `ColumnPosition15` / `COLUMN_POSITION_15` | int | da | — |
| `ColumnPosition16` / `COLUMN_POSITION_16` | int | da | — |
| `ColumnPosition17` / `COLUMN_POSITION_17` | int | da | — |
| `ColumnPosition18` / `COLUMN_POSITION_18` | int | da | — |
| `ColumnPosition19` / `COLUMN_POSITION_19` | int | da | — |
| `ColumnPosition2` / `COLUMN_POSITION_2` | int | da | — |
| `ColumnPosition20` / `COLUMN_POSITION_20` | int | da | — |
| `ColumnPosition3` / `COLUMN_POSITION_3` | int | da | — |
| `ColumnPosition4` / `COLUMN_POSITION_4` | int | da | — |
| `ColumnPosition5` / `COLUMN_POSITION_5` | int | da | — |
| `ColumnPosition6` / `COLUMN_POSITION_6` | int | da | — |
| `ColumnPosition7` / `COLUMN_POSITION_7` | int | da | — |
| `ColumnPosition8` / `COLUMN_POSITION_8` | int | da | — |
| `ColumnPosition9` / `COLUMN_POSITION_9` | int | da | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `Description` / `DESCRIPTION` | nvarchar(500) | da | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `IsSystemRequired` / `IS_SYSTEM_REQUIRED` | bit | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `Name` / `NAME` | varchar(100) | ne | — |

PK: `"Id"`. Indeksi: `"Name") .IsUnique()`.

**APP_USERS** — `AppUser`

| Property / kolona | SQL tip | Null | Default / metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `Email` / `EMAIL` | nvarchar(200) | ne | — |
| `FirstName` / `FIRST_NAME` | nvarchar(100) | ne | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `KeycloakId` / `KEYCLOAK_ID` | nvarchar(100) | ne | — |
| `KeycloakSubjectConfirmed` / `LOGIN_CONFIRMED` | bit | ne | — |
| `LastName` / `LAST_NAME` | nvarchar(100) | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | — |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |
| `Username` / `USERNAME` | nvarchar(100) | ne | — |

PK: `"Id"`. Indeksi: `"Email") .IsUnique()`; `"KeycloakId") .IsUnique()`; `"Username") .IsUnique()`; `"LastName", "FirstName", "Id") .HasDatabaseName("IX_APP_USERS_LastNameFirstNameId"`.

**Relacije (EF snapshot):**

- `RequestedRole`: `"RBBH.ConnectedParties.DL.Entities.Authorization.RoleRequest", "Request") .WithMany("RequestedRoles") .HasForeignKey("RequestId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `RequestedRole`: `"RBBH.ConnectedParties.DL.Entities.Role.Role", "Role") .WithMany() .HasForeignKey("RoleId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `Limit`: `"RBBH.ConnectedParties.DL.Entities.Report.Capital", "Capital") .WithMany() .HasForeignKey("CapitalId") .OnDelete(DeleteBehavior.Restrict`
- `Limit`: `"RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity", "LegalEntity") .WithMany() .HasForeignKey("LegalEntityId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `NotificationDelivery`: `"RBBH.ConnectedParties.DL.Entities.Notifications.ApplicationNotification", "Notification") .WithOne("Delivery") .HasForeignKey("RBBH.ConnectedParties.DL.Entities.Notifications.NotificationDelivery", "NotificationId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `FamilyMember`: `"RBBH.ConnectedParties.DL.Entities.RelatedPersons.FamilyMember", "ParentFamilyMember") .WithMany("ChildFamilyMembers") .HasForeignKey("ParentFamilyMemberId") .OnDelete(DeleteBehavior.Restrict`
- `FamilyMember`: `"RBBH.ConnectedParties.DL.Entities.RelatedPersons.RelatedPerson", "RelatedPerson") .WithMany("FamilyMembers") .HasForeignKey("RelatedPersonId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `RelatedPerson`: `"RBBH.ConnectedParties.DL.Entities.RelatedPersons.RelatedPerson", "RelatedToPerson") .WithMany("RelatedFamilyMembers") .HasForeignKey("RelatedToPersonId") .OnDelete(DeleteBehavior.Restrict`
- `RolePermission`: `"RBBH.ConnectedParties.DL.Entities.Role.Permission", "Permission") .WithMany("RolePermissions") .HasForeignKey("PermissionId") .OnDelete(DeleteBehavior.Cascade) .IsRequired(`
- `RolePermission`: `"RBBH.ConnectedParties.DL.Entities.Role.Role", "Role") .WithMany("RolePermissions") .HasForeignKey("RoleId") .OnDelete(DeleteBehavior.Cascade) .IsRequired(`
- `UserRole`: `"RBBH.ConnectedParties.DL.Entities.Role.Role", "Role") .WithMany("UserRoles") .HasForeignKey("RoleId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `UserRole`: `"RBBH.ConnectedParties.DL.Entities.Users.AppUser", null) .WithMany() .HasForeignKey("UserId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`
- `CodeList`: `"RBBH.ConnectedParties.DL.Entities.Sifarnici.CodeListDefinition", "Definition") .WithMany() .HasForeignKey("DefinitionId") .OnDelete(DeleteBehavior.Restrict) .IsRequired(`

#### RegistryMigrationContextModelSnapshot

**LEGAL_ENTITIES** — normalized baseline

| Property / kolona | SQL tip | Null | Metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | value generated never |

- `b.HasKey("Id")`
- `b.ToTable("LEGAL_ENTITIES", "dbo", table => table.ExcludeFromMigrations())`

**INDIVIDUALS** — normalized baseline

| Property / kolona | SQL tip | Null | Metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `FirstName` / `FIRST_NAME` | nvarchar(100) | ne | — |
| `LastName` / `LAST_NAME` | nvarchar(100) | ne | — |
| `Residency` / `RESIDENCY` | nvarchar(20) | ne | — |
| `JMBG` / `JMBG` | nvarchar(13) | da | — |
| `PassportNumber` / `PASSPORT_NUMBER` | nvarchar(50) | da | — |
| `FBAId` / `FBA_ID` | nvarchar(10) | da | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |

- `b.HasKey("Id").HasName("PK_INDIVIDUALS")`
- `b.HasIndex("JMBG").IsUnique().HasDatabaseName("UX_INDIVIDUALS_JMBG").HasFilter("IS_ACTIVE=1 AND JMBG IS NOT NULL")`
- `b.HasIndex("FBAId").IsUnique().HasDatabaseName("UX_INDIVIDUALS_FBA").HasFilter("IS_ACTIVE=1 AND FBA_ID IS NOT NULL")`
- `b.HasIndex("PassportNumber").IsUnique().HasDatabaseName("UX_INDIVIDUALS_PASS").HasFilter("IS_ACTIVE=1 AND PASSPORT_NUMBER IS NOT NULL")`
- `b.ToTable("INDIVIDUALS", "dbo", t => t.HasCheckConstraint("CK_INDIVIDUALS_FBA", "FBA_ID IS NULL OR (DATALENGTH(FBA_ID) BETWEEN 2 AND 20 AND FBA_ID COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^0-9]%' AND DATALENGTH(FBA_ID)=DATALENGTH(RTRIM(FBA_ID)))"))`

**RELATED_PARTY_LINKS** — normalized baseline

| Property / kolona | SQL tip | Null | Metadata |
|---|---|---|---|
| `Id` / `ID` | bigint | ne | generated on add |
| `Id` / `Id` | long | ne | — |
| `LinkKind` / `LINK_KIND` | nvarchar(20) | ne | — |
| `IndividualId` / `INDIVIDUAL_ID` | bigint | da | — |
| `LegalEntityId` / `LEGAL_ENTITY_ID` | bigint | da | — |
| `RootLinkId` / `ROOT_LINK_ID` | bigint | da | — |
| `ParentLinkId` / `PARENT_LINK_ID` | bigint | da | — |
| `RelationBasis` / `RELATION_BASIS` | nvarchar(500) | da | — |
| `SpecialRelationBasis` / `SPECIAL_RELATION_BASIS` | nvarchar(500) | da | — |
| `DateFrom` / `DATE_FROM` | datetime2 | da | — |
| `DateTo` / `DATE_TO` | datetime2 | da | — |
| `IsIdentifiedStaff` / `IS_IDENTIFIED_STAFF` | bit | da | — |
| `ConnectedWithBank` / `CONNECTED_WITH_BANK` | bit | da | — |
| `SpecialRelationshipWithBank` / `SPECIAL_RELATIONSHIP_WITH_BANK` | bit | da | — |
| `SpecialContract` / `SPECIAL_CONTRACT` | bit | da | — |
| `MalusClawback` / `MALUS_CLAWBACK` | bit | da | — |
| `DeclarationNoFamilyMembers` / `DECLARATION_NO_FAMILY_MEMBERS` | bit | da | — |
| `Status` / `STATUS` | nvarchar(50) | da | — |
| `VerifiedBy` / `VERIFIED_BY` | nvarchar(100) | da | — |
| `VerifiedAt` / `VERIFIED_AT` | datetime2 | da | — |
| `HrExpiryNotifiedFor` / `HR_EXPIRY_NOTIFIED_FOR` | datetime2 | da | — |
| `IsActive` / `IS_ACTIVE` | bit | ne | — |
| `CreatedAt` / `CREATED_AT` | datetime2 | ne | — |
| `CreatedBy` / `CREATED_BY` | nvarchar(100) | ne | — |
| `ModifiedAt` / `MODIFIED_AT` | datetime2 | da | concurrency |
| `ModifiedBy` / `MODIFIED_BY` | nvarchar(100) | da | — |

- `b.HasKey("Id").HasName("PK_RELATED_PARTY_LINKS")`

**REGISTRY_MIGRATION_MAP** — normalized baseline

| Property / kolona | SQL tip | Null | Metadata |
|---|---|---|---|
| `SourceTable` / `SOURCE_TABLE` | nvarchar(30) | ne | — |
| `SourceId` / `SOURCE_ID` | bigint | ne | — |
| `IndividualId` / `INDIVIDUAL_ID` | bigint | da | — |
| `LegalEntityId` / `LEGAL_ENTITY_ID` | bigint | da | — |
| `LinkId` / `LINK_ID` | bigint | ne | — |

- `b.HasKey("SourceTable", "SourceId").HasName("PK_REGISTRY_MIGRATION_MAP")`
- `b.HasAlternateKey("LinkId").HasName("UQ_REGISTRY_MIGRATION_LINK")`
- `b.ToTable("REGISTRY_MIGRATION_MAP", "dbo")`

**Normalized physical relationships / checks:**

- `b.ToTable("INDIVIDUALS", "dbo", t => t.HasCheckConstraint("CK_INDIVIDUALS_FBA", "FBA_ID IS NULL OR (DATALENGTH(FBA_ID) BETWEEN 2 AND 20 AND FBA_ID COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^0-9]%' AND DATALENGTH(FBA_ID)=DATALENGTH(RTRIM(FBA_ID)))"));`
- `t.HasCheckConstraint("CK_RPL_KIND", "(LINK_KIND=N'PHYSICAL' AND INDIVIDUAL_ID IS NOT NULL AND LEGAL_ENTITY_ID IS NULL AND ROOT_LINK_ID IS NULL) OR (LINK_KIND=N'FAMILY' AND INDIVIDUAL_ID IS NOT NULL AND LEGAL_ENTITY_ID IS NULL AND ROOT_LINK_ID IS NOT NULL) OR (LINK_KIND=N'LEGAL' AND INDIVIDUAL_ID IS NULL AND LEGAL_ENTITY_ID IS NOT NULL AND ROOT_LINK_ID IS NULL AND PARENT_LINK_ID IS NULL AND RELATION_BASIS IS NOT NULL AND DATALENGTH(RELATION_BASIS)<=200)");`
- `t.HasCheckConstraint("CK_RPL_DATES", "DATE_TO>=DATE_FROM");`
- `t.HasCheckConstraint("CK_RPL_SELF", "ID<>PARENT_LINK_ID AND ID<>ROOT_LINK_ID");`
- `b.HasOne("RBBH.ConnectedParties.DL.Entities.Registry.Individual", null).WithMany().HasForeignKey("IndividualId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_INDIVIDUAL");`
- `b.HasOne("RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity", null).WithMany().HasForeignKey("LegalEntityId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_LEGAL");`
- `b.HasOne("RBBH.ConnectedParties.DL.Entities.Registry.RelatedPartyLink", null).WithMany().HasForeignKey("ParentLinkId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_PARENT");`
- `b.HasOne("RBBH.ConnectedParties.DL.Entities.Registry.RelatedPartyLink", null).WithMany().HasForeignKey("RootLinkId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_ROOT");`

LEGAL_ENTITIES is excluded from normalized migrations. INDIVIDUALS active filtered unique identifiers; link kind PHYSICAL/FAMILY/LEGAL with appropriate FK combinations; root/parent and date/self checks plus graph triggers. Migration map composite SOURCE_TABLE/SOURCE_ID and unique LINK_ID; sequences IndividualsIdSequence/RelatedPartyLinksIdSequence.



## 12. API & Integration Specification

REST ugovor: JSON DTO, query/path parametri i file responses; actual OpenAPI generated iz controllers u non-Production. Bearer token, trenutni DB grant i culture header. POST/PUT/DELETE provode domen i period; GET ne znači automatski public. Safe ProblemDetails (status, safe title/detail prema handleru, traceId); 401 missing/invalid auth, 403 forbidden, 423 locked, validation 400 ili konkretni controller result, 404 missing/route, 409 konflikt gdje implementiran, 503 readiness/unavailable prema mappingu. Ne izvoditi pozive na live server iz primjera.

Primjer, sintetički (bez tajni): GET https://gateway.example.test/related-parties/api/auth/profile; Authorization: Bearer [server-side token]; Accept-Language: bs. Odgovor s profilom i permissions prema stvarnom DTO-u; greška primjer strukture: {"status":403,"title":"Forbidden","traceId":"synthetic-trace"} (ilustracija, ne doslovni response contract). POST import multipart/form-data, GET export binary workbook; ne tretirati HTML gateway login kao aplikativni JSON. Provjeriti OpenAPI i DTO za točan oblik. Generator niže navodi stvarne route/method attributes i action signature; inherited/combined policies se primjenjuju zajedno. Swagger nije public PROD dokumentacija.

### 12.1 Integration matrix

| Sustav | Transport / autentikacija | Ulaz/izlaz, failure i odgovornost |
|---|---|---|
| Keycloak | HTTPS OIDC code+PKCE; confidential client | issuer, code, tokens, discovery; IAM rješava ticket/keytab/callback; fail closed |
| 3scale APIcast | HTTPS user bearer | gateway prefix + api route, strip prefix, original bearer; Gateway owner mapira sve metode i upload/download; 404/401/403/timeout razdvojiti |
| RelatedPartiesRegDB | EF/SQL encrypted connection, approved account | domain CRUD, audit, migrations; DBA; readiness 503 kad schema/SQL nije spreman |
| DataHub | SQL read-only approved credential | customer search/GCC; no result, ambiguous, unavailable; Data Owner odobrava mapping |
| FinanceMonthly / FinanceDaily / FBA DPD | SQL Server; odobreni SQL login (username/password) | FinRep_db, glava, defaults; odvojeno od Keycloak SSO i bank reference konekcije; Finance/DBA |
| Mail | HTTP HTML mail endpoint, bank approved config | recipient/content samo u mail requestu; delivery state/backlog, ne operativni raw log; mail owner |
| Release metadata | CI build payload → deployment worker → aplikativna DB | Git metadata iz checkouta; nema runtime GitHub API poziva ni GitHub tokena u OCP-u; legacy GET čita DB |
| IIS / OCP | HTTPS/SignalR i container API | hosting/probes, trust/network; infra owner |

### 12.2 API endpoint katalog

#### AuditLogController

Audit response prikazuje čitljive/lokalizovane promjene i kodove dozvola za referencirane ID-eve gdje su dostupni. Audit nije operativni log; pristup je AdministrationRead, a prikaz i retention osjetljivih vrijednosti zahtijeva poslovnu/security kontrolu.

Base: `api/audit-logs`; class authorization: AdministrationRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<ActionResult<object>> GetLogs( [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? tableName = null, [FromQuery] string? action = null, [FromQuery] string? username = null, [FromQuery] string? search = null, [FromQuery] DateTime? dateFrom = null, [FromQuery] DateTime? dateTo = null, [FromQuery] bool includeSummary = true) ` |

#### BankReferenceController

Base: `api/bank-reference`; class authorization: LegalPersonsRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `customers` | class/default | `public async Task<ActionResult<ReferencePage<BankCustomer>>> Customers(CancellationToken ct, string? search = null, int page = 1, int pageSize = 20, bool suggestions = false) ` |
| GET `gcc` | class/default | `public async Task<ActionResult<ReferencePage<BankGroup>>> Groups(CancellationToken ct, string? search = null, int page = 1, int pageSize = 20) ` |

#### CapitalController

Base: `api/capital`; class authorization: Authorize.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | CapitalRead | `public async Task<ActionResult<CapitalDTO?>> Get() ` |
| GET `as-of` | CapitalRead | `public async Task<ActionResult<CapitalDTO?>> AsOf([FromQuery] DateTime date, CancellationToken ct) ` |
| GET `history` | CapitalRead | `public Task<BL.Services.ReferencePage<CapitalHistoryDTO>> History(CancellationToken ct, int page = 1, int pageSize = 20) ` |
| GET `export` | CapitalRead | `public async Task<IActionResult> Export(CancellationToken ct) ` |
| PUT `/` | CapitalEdit | `public async Task<ActionResult<CapitalDTO>> Upsert([FromBody] UpdateCapitalDTO dto) ` |
| POST `/` | CapitalEdit | `public async Task<ActionResult<CapitalDTO>> Create([FromBody] UpdateCapitalDTO dto) ` |

#### CodeListController

Base: `api/code-lists`; class authorization: CodeListsRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<ActionResult<object>> GetCategories() ` |
| POST `categories` | AdministrationWrite | `public async Task<ActionResult<object>> CreateCategory([FromBody] CreateCodeListDefinitionDTO dto, CancellationToken ct) ` |
| GET `categories/definitions` | class/default | `public async Task<IActionResult> Definitions(CancellationToken ct, int page = 1, int? pageSize = null, string? search = null) ` |
| PUT `categories/{name}/status` | AdministrationWrite | `public async Task<IActionResult> SetDefinitionStatus(string name, CodebookStatusRequest input, CancellationToken ct) ` |
| GET `categories/{name}/columns` | class/default | `public async Task<IActionResult> Columns(string name, CancellationToken ct) ` |
| GET `{category}/csv-template` | class/default | `public async Task<IActionResult> CsvTemplate(string category, CancellationToken ct) ` |
| POST `{category}/csv-import` | AdministrationWrite | `public async Task<IActionResult> ImportCsv(string category, IFormFile? file, CancellationToken ct, [FromQuery] bool dryRun = true, [FromQuery] bool allowPartial = false) ` |
| PUT `categories/{name}` | AdministrationWrite | `public async Task<IActionResult> UpdateDefinition(string name, UpdateCodeListDefinitionDTO input, CancellationToken ct) ` |
| DELETE `categories/{name}` | AdministrationWrite | `public async Task<ActionResult<object>> DeleteCategory([FromRoute] string name) ` |
| GET `{kategorija}` | class/default | `public async Task<ActionResult<object>> GetAll([FromRoute] string kategorija, int page = 1, int? pageSize = null, string? search = null, bool exactLanguage = false) ` |
| GET `id/{id:int}` | class/default | `public async Task<ActionResult<CodeListResponseDTO>> GetByID([FromRoute] int id) ` |
| POST `/` | AdministrationWrite | `public async Task<ActionResult<CodeListResponseDTO>> Create([FromBody] CreateCodeListDTO dto) ` |
| POST `{kategorija}` | AdministrationWrite | `public async Task<ActionResult<object>> CreateInCategory( [FromRoute] string kategorija, [FromBody] SimpleValueRequest request) ` |
| PUT `{id:int}` | AdministrationWrite | `public async Task<ActionResult<object>> Update( [FromRoute] int id, [FromBody] UpdateCodeListDTO dto) ` |
| GET `{id:int}/deletion-blockers` | AdministrationWrite | `public async Task<IActionResult> GetDeletionBlockers(int id, CancellationToken ct) ` |
| DELETE `{id:int}` | AdministrationWrite | `public async Task<ActionResult<bool>> Delete([FromRoute] int id) ` |
| GET `{kategorija}/export` | class/default | `public async Task<IActionResult> Export(string kategorija, CancellationToken ct) ` |
| POST `{kategorija}/import` | AdministrationWrite | `public async Task<ActionResult<ImportPreviewDto>> ImportFromExcel( [FromRoute] string kategorija, IFormFile file, [FromQuery] bool dryRun = true) ` |

#### EmailLogController

Base: `api/email-log`; class authorization: CapitalRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public IActionResult Get() ` |

#### LegalEntityController

Base: `api/legal-entities`; class authorization: Authorize.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | LegalPersonsRead | `public async Task<IActionResult> GetAll( [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = null) ` |
| GET `export` | LegalPersonsRead | `public async Task<IActionResult> Export([FromServices] ConnectedPartiesDbContext db) ` |
| GET `{id:long}` | LegalPersonsRead | `public async Task<IActionResult> GetById(long id) ` |
| GET `limits/search` | LimitsRead | `public async Task<IActionResult> SearchForLimits([FromQuery] string? search = null) ` |
| GET `limits/lookup` | LimitsRead | `public async Task<IActionResult> PagedLookup(CancellationToken ct, string? search = null, int page = 1, int pageSize = 20) ` |
| GET `{id:long}/limit-form-data` | LimitsRead | `public async Task<IActionResult> GetLimitFormData(long id) ` |
| POST `/` | LegalPersonsCreate | `public async Task<IActionResult> Create([FromBody] CreateLegalEntityDTO dto) ` |
| PUT `{id:long}` | LegalPersonsEdit | `public async Task<IActionResult> Update(long id, [FromBody] UpdateLegalEntityDTO dto) ` |
| DELETE `{id:long}` | LegalPersonsDelete | `public async Task<IActionResult> Delete(long id) ` |
| GET `import/template` | LegalPersonsCreate | `public async Task<IActionResult> DownloadImportTemplate([FromServices] ConnectedPartiesDbContext db) ` |
| POST `import` | LegalPersonsCreate | `public async Task<IActionResult> Import(IFormFile file) ` |

#### LimitController

Base: `api/limiti`; class authorization: Authorize.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | LimitsRead | `public async Task<ActionResult<List<LimitResponseDTO>>> GetAll([FromQuery] long? legalEntityId = null, [FromQuery] string? matbroj = null, [FromQuery] DateTime? asOf = null) ` |
| GET `page` | LimitsRead | `public Task<BL.Services.ReferencePage<LimitResponseDTO>> Page(CancellationToken ct, long? legalEntityId = null, string? search = null, int page = 1, int pageSize = 20, DateTime? asOf = null) ` |
| GET `export` | LimitsRead | `public async Task<IActionResult> Export([FromServices] ConnectedPartiesDbContext db, [FromQuery] long? legalEntityId = null, [FromQuery] string? matbroj = null, [FromQuery] DateTime? asOf = null) ` |
| GET `{id:int}` | LimitsRead | `public async Task<ActionResult<LimitResponseDTO>> GetByID([FromRoute] int id) ` |
| POST `/` | LimitsCreate | `public async Task<ActionResult<LimitResponseDTO>> Create([FromBody] CreateLimitDTO dto) ` |
| PUT `{id:int}` | LimitsEdit | `public async Task<ActionResult<LimitResponseDTO>> Update([FromRoute] int id, [FromBody] UpdateLimitDTO dto) ` |
| DELETE `{id:int}` | LimitsDelete | `public async Task<ActionResult<bool>> Delete([FromRoute] int id) ` |
| GET `import/template` | LimitsCreate | `public async Task<IActionResult> DownloadImportTemplate([FromServices] ConnectedPartiesDbContext db) ` |
| POST `import` | LimitsCreate | `public async Task<IActionResult> Import(IFormFile file, CancellationToken ct) ` |

#### LocalizationController

Base: `api/localization`; class authorization: ApplicationAccess.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `languages` | class/default | `public Task<RuntimeLanguageList> Languages(CancellationToken ct) ` |
| GET `resources/{language}` | class/default | `public async Task<RuntimeResourcePack> Resources(string language, CancellationToken ct) ` |
| PUT `resources/{language}/{resourceKey}` | AdministrationWrite | `public async Task<IActionResult> Put(string language, string resourceKey, PutRuntimeResource input, CancellationToken ct) ` |

#### ModulesController

Base: `api/auth`; class authorization: ApplicationAccess.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `modules` | class/default | `public IActionResult GetModules() ` |

#### NotificationsController

Base: `api/notifications`; class authorization: ApplicationAccess.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<object> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool unreadOnly = false, CancellationToken ct = default) ` |
| GET `unread-count` | class/default | `public async Task<object> UnreadCount(CancellationToken ct) ` |
| POST `{id:long}/read` | class/default | `public async Task<IActionResult> MarkRead(long id, CancellationToken ct) ` |

#### PeriodLockController

Base: `api/period-lock`; class authorization: ApplicationAccess.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `current` | class/default | `public async Task<IActionResult> GetCurrentState() ` |
| GET `status` | PeriodLockRead | `public async Task<IActionResult> GetPeriodStatus( [FromQuery] int year, [FromQuery] int month) ` |
| POST `lock` | PeriodLockWrite | `public Task<IActionResult> LockPeriod([FromBody] PeriodTargetDto? dto = null) ` |
| POST `unlock` | PeriodLockWrite | `public Task<IActionResult> UnlockPeriod([FromBody] PeriodTargetDto? dto = null) ` |
| POST `request-unlock` | PeriodLockWrite | `public Task<IActionResult> RequestUnlock([FromBody] RequestUnlockDto dto) ` |
| GET `unlock-requests` | class/default | `public async Task<IActionResult> GetUnlockRequests( [FromQuery] string? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) ` |
| GET `unlock-requests/review` | PeriodLockRead | `public Task<IActionResult> GetReviewUnlockRequests([FromQuery] string? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) ` |
| POST `unlock-requests/{id:long}/reject` | PeriodLockWrite | `public Task<IActionResult> RejectRequest([FromRoute] long id, [FromBody] AdminActionDto dto) ` |
| POST `unlock-requests/{id:long}/request-info` | PeriodLockWrite | `public Task<IActionResult> RequestMoreInfo([FromRoute] long id, [FromBody] AdminActionDto dto) ` |
| POST `unlock-requests/{id:long}/respond` | PeriodLockWrite | `public Task<IActionResult> RespondToRequest([FromRoute] long id, [FromBody] RespondDto dto) ` |

#### ReferenceDataController

Base: `api/code-lists/dropdown`; class authorization: Authorize.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `{kategorija}` | class/default | `public async Task<ActionResult<List<CodeListDropdownDTO>>> GetDropdown([FromRoute] string kategorija) ` |

#### RelatedPersonController

Base: `api/related-persons`; class authorization: PhysicalPersonsRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<ActionResult<List<RelatedPersonSummaryDTO>>> GetAll() ` |
| GET `detailed` | class/default | `public async Task<ActionResult<List<RelatedPersonResponseDTO>>> GetAllDetailed() ` |
| GET `{id:long}` | class/default | `public async Task<ActionResult<RelatedPersonResponseDTO>> GetById([FromRoute] long id) ` |
| GET `{id:long}/relationship-tree` | class/default | `public async Task<ActionResult<List<RelatedPersonTreeNodeDTO>>> GetRelationshipTree([FromRoute] long id) ` |
| GET `check-duplicate` | class/default | `public async Task<ActionResult<DuplicateIdentityResponseDTO>> CheckDuplicate( [FromQuery] string? jmbg, [FromQuery] string? passportNumber, [FromQuery] string? fbaId, [FromQuery] long? excludeId = null) ` |
| GET `page` | class/default | `public Task<BL.Services.ReferencePage<RelatedPersonSummaryDTO>> Page(CancellationToken ct, string? search = null, int page = 1, int pageSize = 20, bool expiringSoon = false, bool expired = false) ` |
| GET `export` | class/default | `public async Task<IActionResult> Export([FromServices] ConnectedPartiesDbContext db) ` |
| POST `/` | PhysicalPersonsCreate | `public async Task<ActionResult<RelatedPersonResponseDTO>> Create([FromBody] CreateRelatedPersonDTO dto) ` |
| PUT `{id:long}` | PhysicalPersonsEdit | `public async Task<ActionResult<RelatedPersonResponseDTO>> Update([FromRoute] long id, [FromBody] UpdateRelatedPersonDTO dto) ` |
| DELETE `{id:long}` | PhysicalPersonsDelete | `public async Task<ActionResult> Delete([FromRoute] long id) ` |
| GET `all-family-members` | class/default | `public async Task<ActionResult<List<FamilyMemberResponseDTO>>> GetAllFamilyMembers() ` |
| GET `{id:long}/family-members` | class/default | `public async Task<ActionResult<List<FamilyMemberResponseDTO>>> GetFamilyMembers([FromRoute] long id) ` |
| GET `{id:long}/family-tree` | class/default | `public async Task<ActionResult<List<FamilyMemberResponseDTO>>> GetFamilyTree([FromRoute] long id) ` |
| POST `{id:long}/family-members` | PhysicalPersonsCreate | `public async Task<ActionResult<FamilyMemberResponseDTO>> AddFamilyMember([FromRoute] long id, [FromBody] CreateFamilyMemberDTO dto) ` |
| PUT `{id:long}/family-members/{familyMemberId:long}` | PhysicalPersonsEdit | `public async Task<ActionResult<FamilyMemberResponseDTO>> UpdateFamilyMember( [FromRoute] long id, [FromRoute] long familyMemberId, [FromBody] UpdateFamilyMemberDTO dto) ` |
| DELETE `{id:long}/family-members/{familyMemberId:long}` | PhysicalPersonsDelete | `public async Task<ActionResult> DeleteFamilyMember([FromRoute] long id, [FromRoute] long familyMemberId) ` |
| GET `import/template` | PhysicalPersonsCreate | `public async Task<IActionResult> DownloadImportTemplate([FromServices] ConnectedPartiesDbContext db) ` |
| POST `import` | PhysicalPersonsCreate | `public async Task<IActionResult> Import(IFormFile file) ` |

#### ReleaseNotesController

Base: `api/release-notes`; class authorization: ApplicationAccess.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<IActionResult> Get([FromQuery] string environment = "uat", CancellationToken ct = default) ` |
| GET `tracked` | class/default | `public async Task<IActionResult> ListTracked([FromQuery] string environment = "uat", [FromQuery] int page = 1, CancellationToken ct = default) ` |
| GET `tracked/{id:long}` | class/default | `public async Task<IActionResult> Details(long id, CancellationToken ct) ` |
| GET `tracked/{environment}/{version}` | class/default | `public async Task<IActionResult> Find(string environment, string version, CancellationToken ct) ` |
| PUT `tracked/{id:long}` | ReleaseNotesWrite | `public async Task<IActionResult> Edit(long id, EditReleaseNotes input, CancellationToken ct) ` |

#### ReportController

Base: `api/reports`; class authorization: ReportsRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| POST `daily` | ReportsGenerate | `public async Task<IActionResult> GenerateDailyReport([FromQuery] bool regulatory = false) ` |
| GET `daily` | class/default | `public async Task<IActionResult> GetDailyReports( [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool regulatory = false) ` |
| GET `monthly/fba-periods` | ReportsGenerate | `public async Task<IActionResult> GetFbaPeriods([FromServices] IFinanceMonthlySource finance, CancellationToken ct) ` |
| POST `monthly/{year:int}/{month:int}` | ReportsGenerate | `public async Task<IActionResult> GenerateMonthlyReport(int year, int month, [FromQuery] string? format = null, [FromQuery] bool regulatory = false) ` |
| GET `monthly` | class/default | `public async Task<IActionResult> GetMonthlyReports( [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool regulatory = false) ` |
| GET `export/client/{identifier}` | class/default | `public async Task<IActionResult> ExportClient(string identifier) ` |
| GET `export/all-clients` | class/default | `public async Task<IActionResult> ExportAllClients() ` |
| GET `export/generated/{reportId:long}` | class/default | `public async Task<IActionResult> ExportGenerated(long reportId) ` |

#### RoleCatalogController

Base: `api/role-catalog`; class authorization: AdministrationRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public Task<object> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = null, CancellationToken ct = default) ` |
| GET `{id:long}` | class/default | `public Task<RoleCatalogDTO> Get(long id, CancellationToken ct) ` |
| GET `permissions` | class/default | `public Task<object> Permissions(CancellationToken ct) ` |
| POST `/` | AdministrationWrite | `public async Task<IActionResult> Create(CreateRoleCatalogDTO input, CancellationToken ct) ` |
| GET `{id:long}/deletion` | AdministrationWrite | `public Task<RoleDeletionPlan> DeletionPlan(long id, CancellationToken ct) ` |
| POST `{id:long}/transfer` | AdministrationWrite | `public async Task<IActionResult> Transfer(long id, TransferRoleAssignment input, CancellationToken ct) ` |
| DELETE `{id:long}` | AdministrationWrite | `public async Task<IActionResult> Delete(long id, [FromQuery] DateTime? expectedVersion, CancellationToken ct) ` |
| PUT `{id:long}` | AdministrationWrite | `public async Task<IActionResult> Update(long id, UpdateRoleCatalogDTO input, CancellationToken ct) ` |

#### RoleRequestsController

Base: `api/role-requests`; class authorization: ApplicationAccess.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `options` | class/default | `public Task<object> Options(CancellationToken ct) ` |
| POST `/` | class/default | `public async Task<IActionResult> Submit(CreateRoleRequestDTO input, CancellationToken ct) ` |
| GET `mine` | class/default | `public Task<PagedResponse<RoleRequestDTO>> Mine([FromQuery] string? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] long? requestId = null, CancellationToken ct = default) ` |
| GET `/` | AdministrationRead | `public Task<PagedResponse<RoleRequestDTO>> Review([FromQuery] string? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] long? requestId = null, CancellationToken ct = default) ` |
| POST `{id:long}/approve` | AdministrationRead, AdministrationWrite | `public async Task<IActionResult> Approve(long id, RoleRequestDecisionDTO input, CancellationToken ct) ` |
| POST `{id:long}/reject` | AdministrationRead, AdministrationWrite | `public async Task<IActionResult> Reject(long id, RoleRequestDecisionDTO input, CancellationToken ct) ` |

#### RolesController

Base: `api/roles`; class authorization: AdministrationRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<ActionResult<GetRolesResponseDTO>> GetAllRoles() ` |

#### UsersController

Base: `api/users`; class authorization: AdministrationRead.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| GET `/` | class/default | `public async Task<ActionResult<GetUsersResponseDTO>> GetUsers( [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = null, [FromQuery] string? role = null) ` |
| POST `/` | AdministrationWrite | `public async Task<ActionResult<UserDTO>> CreateUser([FromBody] CreateUserDTO dto) ` |
| PUT `{userId}` | AdministrationWrite | `public async Task<ActionResult<object>> UpdateProfile(string userId, UpdateUserProfileDTO dto) ` |
| POST `{userId}/roles` | AdministrationWrite | `public async Task<ActionResult<object>> AssignOrUpdateUserRole( [FromRoute] string userId, [FromBody] AssignRoleRequestDTO request) ` |
| PUT `{userId}/role` | AdministrationWrite | `public async Task<ActionResult<object>> AssignOrUpdateUserRole( [FromRoute] string userId, [FromBody] AssignRoleRequestDTO request) ` |
| DELETE `{userId}` | AdministrationWrite | `public async Task<ActionResult<object>> DeactivateUser([FromRoute] string userId) ` |
| POST `{userId}/reactivate` | AdministrationWrite | `public async Task<ActionResult<object>> ReactivateUser([FromRoute] string userId) ` |
| DELETE `{userId}/permanent` | AdministrationWrite | `public async Task<ActionResult<object>> DeleteUser([FromRoute] string userId) ` |

#### VerificationController

Base: `api/verification`; class authorization: Authorize.

| Method / action route | Dodatni policy | Action / signature (source) |
|---|---|---|
| POST `physical-person/{id:long}` | PhysicalPersonsEdit | `public async Task<ActionResult<RelatedPersonResponseDTO>> VerifyPhysicalPerson([FromRoute] long id) ` |
| POST `legal-person/{id:long}` | LegalPersonsEdit | `public async Task<ActionResult<LegalEntityDTO>> VerifyLegalPerson([FromRoute] long id) ` |


### 12.3 DTO contract reference

API signatures above referenciraju Request/Response DTO. Kompletni tipovi i field validation source su u DL/DTO; automatski field inventory u 21.4 (bez stvarnih primjera PII). Production contract izmjena zahtijeva kompatibilnost, swagger diff/contract test i provjeru eksternih consumers prije uklanjanja endpointa.

## 13. Security, Authentication & Authorization

### 13.1 SSO i session lifecycle

Centralni Keycloak server je SPNEGO/Kerberos service provider s odgovarajućim SSO keytabom. Corporate HIID/YubiKey logon omogućava ticket prema politici klijenta/domene; browser mora biti podešen da pregovara s odobrenim IAM originom. Portal koristi OIDC confidential client, authorization code + PKCE; scope openid profile email roles offline_access. IAM registruje tačan /signin-oidc i /signout-callback-oidc. App ne provjerava Kerberos ticket sama, ne preuzima YubiKey key i ne nosi keytab u ZIP-u. Valid ticket ili postojeća centralna sesija očekivano daju automatski login bez ručnog unosa; kad nemaju validan ticket/SAML/OIDC centralni session ili policy traži user interaction, ne zaobilaziti autentikaciju. Browser cookie Secure HttpOnly, osmosatni absolute/non-sliding lifetime; access/refresh tokeni zaštićeni server-side, ne u browser cookie niti JavaScriptu. Refresh prije expiry, scoped handler i session store. IDistributedCache u procesu SingleWorker; recycle gubi token sesiju i circuit; stale cookie se odbija, novi challenge ide Keycloak-u. Persistent Data Protection keys pod dedicated app-pool identity, zaštićeni DPAPI/registry po IIS policy, stabilna application name po targetu. Nema Redis/SQL session store; više workera/farm unsupported bez promjene arhitekture. Logout/sesija, centralna politika opoziva i reauthentication testirati.

API JWT validacija potpisa, issuer-a i roka važenja. API audience je opcionalan: ako je konfigurisan, validira se; bez njega se provjerava potpisani Keycloak claim `azp` (tačan ClientId) i payload `typ=Bearer`. UAT provjeriti odabrani režim i trust iako je runtime Development. Režim bez audience mappera kompatibilan je s pristupom Data Products, uz dodatnu provjeru klijenta; nije ekvivalentan namjenskoj API audience kontroli. Prvi pristup automatski povezuje jedinstveni aktivni lokalni zapis prema centralnom AD/HIID `preferred_username` iz validiranog tokena. IAM garantuje da je username jedinstven i ne može ga mijenjati zaposleni. Email je kontakt, bez provjere email_verified i bez Keycloak Admin API-ja. LOGIN_CONFIRMED ostaje tehnički marker zamjene privremenog identifikatora stvarnim sub-om, bez ručne potvrde ili blokade dodijeljenih rola kod prvog SSO pristupa. Naknadne promjene emaila/usernamea ne prevezuju već vezani subject. Aktuelni grantovi iz baze; ne vjerovati samo UI visibility. Class/method policy katalog u 12; guest i HR iz 02. Four-eyes i self/last-admin kontrole su poslovna autorizacija, ne IAM uloge.

### 13.2 Threat Model / kontrole

| Threat | Kontrola u dizajnu / potrebna verifikacija |
|---|---|
| Spoofing | OIDC PKCE, signed JWT issuer/expiry and configured audience or client-bound access token; verify replay/invalid token, secure cookie |
| Tampering | TLS, backend validation, SQL parameterization/EF, no broad EXECUTE/DDL, concurrency, audit |
| Repudiation | Actor provenance, immutable-at-UI audit, trace correlation; odobriti retention |
| Information disclosure | Server token store, restricted ZIP, safe exceptions/logs, PII classification and export rights |
| Denial of service | Import limits/pagination/timeouts, gateway limits, metrics; capacity/load test TBD |
| Elevation of privilege | DB grants, policy per action, four-eyes, self/last-admin, read-only DataHub, role review |
| Log forging | SafeRequestLog known method constants/route templates/canonical trace IDs; no raw path/method headers |
| Sensitive mail logs | recipient/subject/body not in operational logging; check mail failures and sinks |
| XSS/CSRF | Framework encoding and auth/cookie flow; verify antiforgery on applicable mutating browser endpoints, CSP/headers as security review |
| Dependency compromise | Vendored RBI source manifest, version review, CodeQL and dependency scan by approved tooling |

Security acceptance: test 401/403, expired token, unsafe correlation inputs, invalid issuer/audience (strict mode), wrong or missing azp and non-access-token types (compatibility mode), role change, session recycle, forbidden mutations, malicious Excel/CSV fields, log leakage, exposed secrets. Do not claim ASVS conformance from code. Earlier Keycloak secret in Git history is release blocker until authorized owner rotates/purges exposures; do not include its value or rewrite tags/history without approved change. User secrets for local, env/secret manager preferred for server; if approved internal ZIP must include confidential secret, only server-side config and restricted transfer ACL, never public artifact/email/wwwroot. Privacy owner confirms lawful basis, retention, data subject handling, reporting recipients and security classification. No regulatory compliance attestation here.

## 14. Reporting & Regulatory Data

### 14.1 Poslovni i tehnički ugovor

Daily/monthly registry reporting, FBA/FINREP, per-client/all-client exports and generated report download. Input: period/presjek, registry identities/links, capital/limits, finance source. Generate persists snapshot with provenance; read/download separate authorization. Backend ReportService and partials Fba/Finrep/Workbooks, SqlFinanceMonthlySource, ReportController. Legacy lokalni izvještaj nije zamjenski regulatorni izvor; regulatorne putanje zahtijevaju konfigurisan i dostupan bankarski presjek. Isključeni prekidači ne predstavljaju odobrenje za finansijski fallback. Failure scenarios: source table missing, id ambiguous/missing, duplicated rows, currency/period mismatch, source unavailable, invalid calculation, unauthorized generate, locked write. Reconcile totals vs approved source before external use.

S1 confirmed FINREP mapping source `Finrep_db.Monthlyhistory.Bilans_stanja_mjesecni_xx` (xx evolving report-date suffix); final registry exposure requirement = `Bilans_exponiranost_bez_Ulaganja_sredstava_poreza + VB_Ukupno`. Original XLSX includes mappings and GL adjustments. Exact runtime table and formula controlled by FinanceMonthly options and ReportService implementation; confirm approved date-specific mappings, no claim all code calculations equal spec. Distinguish exposure, capital base, limits and percentages; avoid dividing by missing/zero capital, validate rounding and unit with Finance/Risk. Include entries without partija following approved per-person grouping and totals; WCV historical SQL files are not evidence of an active report feature.

```mermaid
flowchart LR
 REG[(FL/PL/links)] --> JOIN[Identity and period matching]
 FIN[(Approved FINREP monthly)] --> JOIN
 CAP[(Capital/limits)] --> CALC[Calculation and validation]
 JOIN --> CALC
 CALC --> SNAP[(Generated snapshot/provenance)]
 SNAP --> XLS[Excel output]
 SNAP --> REC[Finance reconciliation]
 REC --> APPROVAL[Business approval before reporting]
```

### 14.1.1 Runtime finansijski izvori i konfiguracija

| Izvor | Namjena | Uslov |
|---|---|---|
| FinRep_db.Core.Bilans_Stanja_Mjesecni i MonthlyHistory.Bilans_Stanja_Mjesecni_* | Interni mjesečni/FINREP i FBA exposure | Tačan završeni mjesec, konfiguracija i dostupni redovi |
| FinRep_db.Core.Bilans_Stanja_Dnevni i DailyHistory | Dnevni interni presjek | Tačan datum, ne proizvoljno zadnji presjek |
| FinRep_db.Dimensions.FiltersCatalog / DimensionFilters | Dinamički mapping registra | AliasDescription = Related Parties Register; validan katalog |
| glava.dbo.RBBH_Kalendar | Bankarski kalendar | Dan obrade mora imati Izvjestavanje=1; izvještaj za prethodni dan |
| defaults.dbo.KasnjenjaPL_Dnevna | FBA DPD (Dani za FL / DaniPrag za PL) | Čitljiv i prisutan odgovarajući presjek |
| Bank reference (DataHub, zasebna konekcija) | Porezni/customer/GCC lookup | Ne poistovjećivati s finance connection stringom |

UAT Development profil: FinanceMonthly:Enabled, FinanceMonthly:InternalByParty, FinanceDaily:Enabled uključeni; Production default isključen do odobrene aktivacije. FinanceMonthly__ConnectionString je tajna kroz odobreni Secret / lokalni user-secrets. Koristi se SQL username/password, ne Kerberos; SQL string mora odabrati SQL autentifikaciju bez integrated security. Builder zadržava odabrani auth, postavlja ConnectTimeout=5, Encrypt=true, TrustServerCertificate=true. Posljednje šifrira transport, ali ne provjerava identitet servera; evidentirati sigurnosni exception i s DBA/InfoSec planirati validaciju certifikata. Ne stavljati stvarne connection stringove, korisnike ili lozinke u dokument/log. FinanceDaily:Database=glava. Keycloak SPNEGO/Kerberos ostaje odvojena autentifikacija korisnika portala.

Period discovery koristi katalog i direktne provjere do 12 završenih mjeseci kad katalog ne daje objekte; stariji periodi preko vidljivog kataloga ili eksplicitnog MonthlyTables. SELECT TOP(0) ne dokazuje prisutnost podataka. Generisanje provjerava odabrani datum i stvarne redove; FBA prvo učitava DPD, zatim exposure. Nema zamjene traženog datuma drugim datumom niti pretvaranja nedostupnog presjeka u nule. Nula je legitimna samo za dostupne podatke i odobrenu transformaciju.

### 14.1.2 Performance, mapping i dijagnostika

- SQL mjesečni command timeout 90 s; portal InternalMonthlyReports deadline 180 s, obični Reports 30 s. 3scale/OCP timeout provjeriti odvojeno. DPD pojedinačni command timeout 30 s. Ne produžavati timeout bez mjerenja.
- SqlFinanceMonthlySource provjerava upotrebljiv indeks s vodećim client key (metadata timeout 5 s). Mali skup i odgovarajući tip/kolacija mogu koristiti native key lookup; kad nema odgovarajućeg indeksa ili skup zahtijeva drugačiji plan, preferira se jedan scan s HASH JOIN i parametriziranim skupom klijenata. Ne kreiraju se trajni indeksi niti stored procedure u izvornim bazama. DBA procjenjuje plan, IO, statistike, blokade i prikladan indeks; testirati vodeće nule, razmake i više klijenata.
- Interni obračun i FBA UIKR nisu ista metrika; FBA isključuje FBA_BS 720; DPD null nije automatski 0. Preklapanje 1120101/1120103 za relevantne iznose zaustavlja obradu. Odobreni mapping i workbook reconciliation ostaju obavezni.
- Dijagnostika: 409 finance.calendar_closed (legitimna zabrana dnevnog), 503 finance.query_timeout (SQL -2 u execution/read fazi), 503 finance.source_unavailable (npr. SQL 923 restricted mode ili 4060 nedostupna baza). Log Phase, SqlNumber/SqlErrors, broj klijenata/redova, ElapsedMs i TraceId prema dostupnosti. Bez raw SQL s identifikatorima, tajni ili klijentskih podataka. Razlikovati command timeout, otvaranje konekcije i gateway timeout.
- Evidencija korisnice 21.12.2026 (lokalni test; nije ponovljen u dokumentacijskom pregledu): kalendar nema naredni označeni dan u momentu provjere; kasnije glava = RESTORING, defaults = ONLINE / RESTRICTED_USER bez pristupa; FinRep_db = ONLINE / MULTI_USER s pristupom. Mjesečni izvještaj sačuvan za 30.11.2026, obuhvat 1 od 3 lica. Potvrđuje parcijalno izvršenje, ne tačnost svih iznosa niti kompletnost registra. Dnevni/FBA ostaju blokirani dok odgovarajući izvor nije dostupan i usaglašen. DBA treba potvrditi raspored restore/restricted windows i pristup pod stvarnim runtime SQL loginom; ne mijenjati režim baze iz aplikacije.

Detaljni read-only upiti i prihvatni testovi: [Regulatory reporting UAT](REGULATORY-REPORTING-UAT.md).

### 14.2 Field lineage review matrix

| Output family | Business source | Transformation/verification |
|---|---|---|
| Registry identity | FL/PL registry and relationship | Identity mapping, duplicates, residency, entity type, effective link dates |
| Core reference identifiers | DataHub lookup | approved tax/customer/GCC mapping; avoid ambiguous matches |
| On-balance exposure | approved FINREP monthly | balance column/config and date, GL mapping, numeric unit |
| Off-balance exposure | approved monthly VB | configured off-balance column, source filters |
| Total exposure | S1 formula | approved on-balance + VB; compare individual/group totals |
| No-partija rows | financial source and registry identity | aggregate per person using approved identity and compare inclusion in totals |
| Capital / supplementary capital | CapitalHistory, as-of | applicable date and approved denominator |
| Limits | Limits and legal-client linkage | valid period/type/identity; reconcile |
| FBA/FINREP specific fields | approved workbook mapping and ReportService partial | field-by-field reconciliation and Finance/Risk sign-off |
| Report snapshot | Report persistence | provenance/date/source authority/generation audit |

### 14.3 Reconciliation procedure

1. Freeze approved source, target period, version of template and mapping. Record code commit and date; use masked UAT data.
2. Match all output columns to source system/schema/table/field, filters, transformations, null rules, units/rounding, group keys and reference data; resolve differences with Finance. Do not populate mappings from guesswork.
3. Compare row count, distinct identifiers, unmatched/duplicate identifiers, totals per client, type, group and all clients; check blank/no-partija, zero/negative and missing source cases.
4. Reconcile FINREP mapping and FBA workbook against approved reference with signed evidence. Snapshot marked non-authoritative must not be used as official output.
5. Archive approved result under access/retention policy. Actual field mapping catalogue of financial workbooks requires controlled Finance review; source file inventory in appendices avoids copying real client records.

### 14.4 Implementirani workbook mapping (source-derived)

Dnevni workbook: header row 3, data row 4; Person type (FL/PL localized), identifier = Customer, name = Name, account = Party, balance = Balance, off-balance = OffBalance, total = Balance + OffBalance. Internal monthly workbook: header row 2; date, InternalMonthlyMetrics order, type/customer/name/party. V/W export indices 20/21 zamijenjeni radi kompatibilnosti s MCH primjerom; blank party is displayed as localized no-account. Snapshot array order is not changed.

FBA monthly: period valid year/month, month end must precede current UTC date; configured finance and CanReadDailyFinance required; empty register 409, source not configured/missing clients 503. Exposure and DPD fetched independently; OSNOV_POVEZANOSTI description matched by unique code or label; generated snapshot audit GENERATE. Output workbook:

| Column | Source / mapping |
|---|---|
| Redni broj | row index + 1 |
| ID / FBA | FBA identifikator nerezidenta; za rezidenta prazno (ne broj pasoša) |
| Identifikacijski/matični broj | person.Identifier or blank |
| Naziv / Ime i prezime | person.Name |
| Regulatorno izvještavanje | item.Exposure from finance ReadForFba.TotalExposure |
| Osnov povezanosti | person.Basis or blank |
| Povezano lice sa Bankom | IsConnected (DA/NE/blank) |
| Lice u posebnom odnosu | SpecialRelationship (DA/NE/blank) |
| NKF | FL SpecialBasis equals NKF; PL blank |
| Prokuristi | FL SpecialBasis equals PROKURISTA; PL blank |
| Izjava o nepostojanju članova obitelji | NoFamily flag |
| Poseban ugovor (8) | SpecialContract flag |
| DPD | Dpd when present, else blank |
| Malus & Clawback | MalusClawback flag |
| Sadržaj referentnih članova ZoB | BasisDescription from codebook |

Exposure workbook: Naziv=Name/Naziv, Limit izloženosti=ExposureLimit, trenutna/regulatorna izloženost=CurrentExposure, valuta=Currency, regulatorni/osnovni kapital=RegulatoryCapital/CoreCapital, kreirao=CreatedBy, FINREP adds Matbroj, BalanceExposure and OffBalanceExposure; breach when CurrentExposure > ExposureLimit. This maps source workbooks, not regulator sign-off.

InternalMonthlyMetrics in ReportService.cs code mapping (direct filter identifiers, not GL account numbers by assumption):

| Metric | Direct configured filter IDs / derived |
|---|---|
| Krediti | '1020100', '1020101', '1020102', '1020108' |
| AVR_PVR_Krediti | '1020105', '1020104' |
| Efekti_Modifikacija | '1020106' |
| IV_FV | '1020110', '1020204' |
| Gotovina_gotovinski_ekvivalenti_OR | '1010100', '1010200', '1010202', '1010204', '1010300', '1010400' |
| Vrijednosni_papiri | '1030100', '1030101' |
| Kamate_Naknade | '1010206', '1010302', '1020200', '1020201', '1020300', '1030200', '1020202' |
| Ulaganja_FV | '1040100', '1040101', '1040200', '1040201' |
| Ostala_finansijska_imovina | '1020400' |
| Ukupna_Fin_imovina | Derived aggregate; verify formula against source/mapping |
| Unaprijed_placeni_porez_na_dobit | '1080100' |
| Odgodjena_poreska_imovina | '1080101' |
| Stalna_Sredstva | '1090100', '1090101', '1090102', '1090200', '1090201', '1090300', '1090301', '1090302', '1100200', '1100201', '1110100' |
| Ulaganja_u_zavisna_drustva | '1070300', '1070200', '1070301' |
| Ostala_nefinansijska_imovina | '1120100', '1120102' |
| Ukupna_Nefin_imovina | Derived aggregate; verify formula against source/mapping |
| Bilans_exponiranost | Derived aggregate; verify formula against source/mapping |
| Bilans_exponiranost_bez_Ulaganja | Derived aggregate; verify formula against source/mapping |
| Bilans_IV | '1010201', '1010203', '1010301', '1010304', '1020103', '1020109', '1020203', '1020301', '1020401', '1030102', '1030203' |
| Bilans_Neto | Derived aggregate; verify formula against source/mapping |
| VB_Potencijalne_obaveze | '4010100', '4010101', '4010102', '4010104', '4010109' |
| VB_Neiskoristeni_limiti | '4010103', '4010105', '4010106' |
| VB_Ukupno | Derived aggregate; verify formula against source/mapping |
| VB_IV | '2080100' |
| VB_Neto | Derived aggregate; verify formula against source/mapping |
| Ukupno_Bilans_VB | Derived aggregate; verify formula against source/mapping |
| Ukupno_IV | Derived aggregate; verify formula against source/mapping |
| Bilans_VB_Neto | Derived aggregate; verify formula against source/mapping |

The exact source filters and aggregate operations remain subject to signed Finance reconciliation; mapping above is implementation evidence.

## 15. Infrastructure & Deployment

### 15.1 Environments

| Environment | Portal | API | Identity / DB |
|---|---|---|---|
| Local | HTTPS localhost:5002 | HTTP localhost:5000/ | approved test realm/DB, user-secrets/local .env; no bypass |
| UAT | https://rpregister.cbswebuat.mbdom.rbbh | https://related-parties-register-product-3scale-apicast-production.apps.ocp4test2.mbdom.rbbh/related-parties-register/ | checked-in non-secret UAT profile, approved client/secret, Development runtime, explicit security config |
| PROD | https://rpregister.mbdom.rbbh | PROD gateway TBD | PROD realm/client/approved secret TBD; Visual Studio PROD profile exists; Production runtime |

Never reuse UAT client, DB or URLs on PROD. Gateway trailing slash critical: relative api/auth/profile must preserve path prefix. 3scale strip only prefix so API receives /api/auth/profile. No extra app key configured, clarify if product requires. TLS/enterprise CA, firewall, DNS, upload constraints and SignalR/WebSocket separately verified. Root path hosting assumed; virtual directory requires explicit testing.

### 15.2 Local developer onboarding

.NET SDK 10, Visual Studio supporting .NET 10, approved SQL access, git and Node/Playwright only when browser testing. Clone repository; checkout development; restore/backend and frontend solutions, build/test. Backend .env ignored with KeycloakSettings__Issuer/ClientId/ClientSecret, Database__ServerName/Name and Email__From/SendEmailWithHtmlBodyUrl approved config; run from backend dir. Frontend user-secrets Apis:BaseUrl=http://localhost:5000/, Authentication:Authority/ClientId/ClientSecret; use HTTPS dev cert and start portal. Environment Development; no default auto migrations. Never connect destructive tests to shared/UAT/PROD DB. BrowserHost tests synthetic identity loopback only, not deployment.

```powershell
dotnet restore RelatedPartiesRegister/RelatedPartiesRegister.slnx
dotnet build RelatedPartiesRegister/RelatedPartiesRegister.slnx
dotnet test RelatedPartiesRegister/RelatedPartiesRegister.slnx
dotnet restore RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx
dotnet build RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx -p:UseDistinctBrowserHostAssemblyName=true
dotnet test RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx -p:UseDistinctBrowserHostAssemblyName=true
```

### 15.3 Configuration inventory

| Key/group | Responsibility |
|---|---|
| Apis__BaseUrl | portal gateway or local API; exact trailing slash |
| Authentication__Authority/ClientId/ClientSecret | portal IAM approved confidential client |
| AuthenticationSession__Mode | SingleWorker |
| Deployment__Target / AllowedHosts | UAT/PROD, public host/probe |
| Database__ServerName/Name/IntegratedSecurity/User/Password | backend SQL target and least privilege |
| Database__ApplyMigrations / UseNormalizedRegistry | default false; no auto shared migrations; normalized only approved cutover |
| KeycloakSettings__Issuer/PublicIssuer/ClientId/ClientSecret/Audience | backend JWT and client contract; Audience optional (remove legacy variable in compatibility mode); no admin client credentials or service-account lookup required |
| BankReference__Enabled/ServerName/Database/User/Password | DataHub, read-only approved override; partial credentials invalid |
| FinanceMonthly__Enabled/ConnectionString/CustomerKeyColumn/Currency/BalanceColumn/OffBalanceColumn | approved SQL login via Secret; MonthlyTables mappings; InternalByParty and FinanceDaily__Enabled/Database; see 14.1.1 |
| Email__From/SendEmailWithHtmlBodyUrl | backend HTTP mail |
| Localization__LanguagesCodebook/LanguagePacksCodebook/DefaultLanguage | canonical LANGUAGES/LANGUAGE_PACKS and default BS |
| Cors__AllowedOrigins, AllowedHosts | Approved origins and hosts. Backend requires no custom ReverseProxy settings, matching Data Products. |
| Application__PublicUrl | correct environment IIS link in messages |
| ReleaseNotes__DeploymentPayload | legacy optional override; normally metadata is built into the image |

### 15.4 Frontend IIS release — Visual Studio

1. Confirm exact current approved rotated client secret. Copy Deployment/UAT/appsettings.local.example.json → appsettings.UAT.local.json (ignored) and insert private value via approved process. Prefer server secret if supported; existing profile requires local file. Never publish user-secrets or keytab.
2. Open RelatedPartiesRegisterPortal.slnx → right-click portal project → Publish → UAT profile. Release / framework-dependent .NET 10, Development runtime marker. Profile stamps UAT non-secret gateway, realm/client, AllowedHosts, Deployment:Target and SingleWorker. 
3. Inspect bin/Publish/UAT contents for DATA_CORE.dll, web.config, appsettings.json, appsettings.Development.json and static assets. No source, tests, secret exposure in wwwroot. Zip **contents**, not outer publish folder. Private server config only through approved restricted IIS transfer.
4. IIS administrator: .NET 10 Hosting Bundle/ANCM, HTTPS binding, WebSockets, one dedicated worker identity, Maximum Worker Processes=1, persistent protected keys (Load User Profile=True and setProfileEnvironment=true or approved registry), no unapproved overlap; correct environment overrides; exact public callbacks registered in Keycloak. Smoke after recycle.
5. PROD Visual Studio profile exists; copy Deployment/PROD/appsettings.example.json to ignored appsettings.PROD.local.json and configure approved non-secret URL/realm/client. Set Authentication__ClientSecret on IIS, not in ZIP. Don't copy UAT. Verify Production flags, selected JWT validation mode, TLS and gateway routing. Backend does not register application-specific forwarded-header middleware. IIS uses standard RBI.Hosting defaults; direct backend OIDC redirects, if used outside the supported portal flow, require independent verification. For the existing UAT client without a dedicated API audience, coordinate the backend rollout with removal of `KeycloakSettings__Audience` from OCP Secret/Deployment, restart the workload and confirm signed access-token claims `azp=ClientId` and payload `typ=Bearer` locally without exposing credentials. Keycloak mapper and IIS redeployment are not required solely for this change if these claims match. Prefer explicit resource audience when enabled by IAM.

### 15.5 Backend CI/CD and database deployment

Workflows build-and-push-artifact.yaml, codeql.yml, deploy-to-ocp.yaml. Build backend root context Dockerfile and publish image on release* push/manual; frontend not deployed by pipelines, test suites not run by these workflows. GitHub environment variables PROJECT_PATH, SOLUTION_PATH, NUGET_CONFIG_PATH, IMAGE_NAME, ARTIFACTORY_REGISTRY/REPOSITORY/USERNAME, OCP_SERVER/PROJECT_NAME, DOTNET_VERSION and protected ARTIFACTORY_TOKEN/OCP_TOKEN. Deploy workflow sets Application__PublicUrl; other API config/trusted CA provision separately. CodeQL main/development/release-* and PR/manual; reanalyse each affected branch, not dismiss old findings solely on development fix.

DB release: restore local EF tool, review migration/scripts, submit through central database repo rbbh-coredb-microsvcdb-cac branch from UAT, matching schema path and PR, issue template with script/PR/db_name/dependencies/rollback, GO-UAT → QA → GO-LIVE → Close according to approved process. DBA validates then deploys before/with API; no OCP DDL. Perform sequence in 11 for procedure removal or normalized cutover, stop old writers. 
Post-release checklist: readiness/live, DB parity, SSO, token refresh, expected role, forbidden mutator, 3scale route/path, upload/export file, correlation, mail, deep links, UI guide and report authority. Rollback: approved previous artifact plus compatible data state, back up/rehearse, no old procedure-dependent binary after removal, stop writers, incident escalation; no destructive unsupported rollback. PROD deploy acceptance sign-off by named owners.

## 16. Testing & Quality Assurance

Test scope: code-level unit, SQL integration, Playwright browser fixture, API contract/negative, full E2E real infrastructure, performance, migration, security, UAT and regression. Entry: version/commit, approved test env/accounts/data, schema ready, mapping approved, no uncontrolled secrets. Exit proposal: all critical business/security scenarios passed, no unresolved blocker, trace evidence and business/QA/infra sign-off or accepted exception. Test record: TC ID, linked FR/RULE, env/commit, preconditions, steps, expected, actual, status (not run/pass/fail/blocked), evidence and defect. All proposed below are **Not run in this documentation task**; test existence is not test execution.

| TC | Preconditions / steps | Expected result |
|---|---|---|
| TC-01 | Valid bank ticket/SSO; open IIS /app; repeat after session expiry | No manual login when central policy allows; invalid token blocked |
| TC-02 | Use active assigned and unassigned/disabled accounts; call protected endpoint directly | Correct DB grants, unauthorized 401/403 |
| TC-03 | FL create valid, duplicate, invalid residency identifier/FBA 11 digits, update/delete | Only valid write, informative error, controlled delete/audit |
| TC-04 | PL valid DataHub/GCC then invalid number, empty other ID, no result/ambiguous/outage | Correct lookup and explicit failure distinctions |
| TC-05 | Create family link; check immediate family values; cycle/self and change basis | Valid graph; invalid links blocked; defaults enforced |
| TC-06 | Creator tries verify; separate authorized user verifies; concurrent mutation | Own confirmation rejected; concurrency handled |
| TC-07 | Enter dated capital/dopunski; compare earlier as-of and export | Approved historical values, correct date |
| TC-08 | Add valid limit; change type to inactive; filter/export | Valid link and codebook; invalid blocked |
| TC-09 | Generate day/month, compare approved finance mapping, no-partija, disable source | Reconciled results; non-authoritative explicitly marked |
| TC-10 | Lock; attempt prohibited write; request/review/info/reject/approve | 423, controlled state transitions, audit |
| TC-11 | Download new XLSX, invalid and valid rows, > limit, paste invalid code, export | Row/field errors, no bypass, expected workbook |
| TC-12 | Codebook create/modify, duplicate, dry-run CSV, partial option | Expected active options and validation |
| TC-13 | Request role, approval/rejection; duplicate identity, self/last-admin and role transfer | Current grants, safe mutation |
| TC-14 | Create HR event/expiry, read in-app, restart worker; simulate mail outage then restore | Delivery retry/status; read persisted; no new duplicate event due solely to restart |
| TC-15 | Create and edit business record; inspect audit as granted/non-granted user | Actor/action/change as implemented, restricted access |
| TC-16 | Switch BS/EN/DE, modify approved test pack, simulate refresh failure | DB runtime resources, fallback semantics |
| TC-17 | Tracked version, IT edit, non-IT denial, mismatched environment payload | Correct version/authorization, invalid payload not accepted |
| TC-18 | IIS→Keycloak→gateway→backend including prefix, upload, refresh, logout, recycle, invalid issuer/audience or wrong client/token type according to JWT mode | End-to-end works; stale session rejected; no raw bearer in browser |
| TC-19 | Mail success/failure and raw log review; malicious line breaks in request | No recipient/subject/body or raw user input in operational log |
| TC-20 | Guide and error path; empty/unavailable source and trace | Helpful safe error; navigation/localization |
| TC-21 | DBA rehearsal legacy→normalized; both migration histories; counts, graph, sequences and permissions | Equal data, no custom stored procs, readiness success |
| TC-22 | Axe, keyboard, mobile 375px; BS/EN/DE and six browser fixture roles | No critical accessibility/permission regression |
| TC-23 | Large representative dataset, pagination, exports, gateway latency | No uncontrolled memory/timeout; SLA TBD |

Traceability Matrix: BR-01 → FR-03/04/05 → UC-03/04/05 → RULE-01..07 → related-persons/legal-entities → TC-03/04/05/21; BR-02 → FR-02/06/13 → RULE-08/13/14 → TC-02/06/13; BR-03 → FR-07/08/09 → RULE-10/11/12 → TC-07/08/09; BR-04 → FR-10 → RULE-09 → TC-10; BR-05 → FR-11/12/16 → RULE-06/17 → TC-11/12/16/22; BR-06 → FR-14/15/19 → RULE-15/16/18 → TC-14/15/19; BR-07 → FR-01/17/18/20 → TC-01/17/18/20/21/23. Use source endpoint and service catalogue for implementation links. No test coverage percentage inferred without running/report evidence.

Execution commands in 15, backend SQL integration RBBH_TEST_SQLSERVER disposable server without initial catalog; creates/drops test DBs; never use production. BrowserHost synthetic loopback only, BROWSER_FIXTURE_ROLE admin/gost/kapital/PL/limiti/FL; npm ci, npx playwright install chromium, npm test under Tests/Web.Blazor.Browser. UseDistinctBrowserHostAssemblyName=true to avoid assembly collision. Lighthouse test fixture mobile/desktop budgets and populated dataset separately; actual UAT latency must be measured. CodeQL new run per branch and findings triage. Defect: title, env/commit, steps/data masked, expected/actual, impact, trace, severity and fix/retest. Test Summary: counts pass/fail/blocked/not run, open defects, exclusions, sign-off; not generated without execution.

Dodatne regresije nakon source baselinea (Not run u dokumentacijskom zadatku): SQL username/password i odabrani auth nisu zamijenjeni integrated security; TLS/connection timeout opcije; period discovery bez vidljivog kataloga; exact-date daily/monthly; nedostajući DPD ili restricted/restoring source ne smije kreirati snapshot; indeksirani lookup vs bounded scan daje isti rezultat; djelimičan obuhvat, FBA nonresident ID, null DPD, overlap filtera, safe Phase/SqlNumber logovi; logout lifecycle i progress bez izmišljenog procenta. Postojeći testovi: FinanceConnectionOptionsTests, FinanceMonthlySourceSqlTests, ReportGenerationStatusTests, LogoutStateTests. Prije PROD usporediti SQL i workbook rezultate sa Finance/Risk; ne tretirati postojanje testova kao prolaz.

## 17. Operations & Application Support

### 17.1 Responsibilities/runbook

Application Support intake → classify business, permissions, infra or data → identify environment/time/trace → isolate portal/gateway/API/SQL/mail → escalate owner → resolve/change → regression and incident closure. Never share token or PII in ticket. Live /health/live process; /health/ready DB and schema, 503 if not ready; portal health process only. /metrics access restricted; monitor SQL/schema error, gateway latency/4xx/5xx, SSO failures, report exceptions, worker backlog, memory, app-pool recycle. Actual alert platform, thresholds, availability target, on-call contacts TBD. Use Serilog safe correlation; business audit separate. Support must not manually mark delivery or unlock period in SQL without approved change and audit.

| Symptom | Triage | Owner / recovery |
|---|---|---|
| Login prompt/loop | central SSO ticket/policy, callback, clock, cookie, discovery, CA, redirect | IAM/IIS; fix approved config; no auth bypass |
| Portal API unauthorized | token/session, issuer, configured audience or client/token type, 3scale header mapping, DB linkage/active grants; status null can be client-side absence, not HTTP 401 | IAM/Gateway/API |
| 403 | current role/perms, actor constraints | Business/admin; no self-grant |
| 404/HTML through gateway | prefix slash, relative route, method mapping, upstream redirects | Gateway |
| 423 | period state and workflow | Period owner |
| Report 409 / 503 | Calendar closed vs finance timeout/unavailable; SQL phase/number, source state i runtime login, gateway deadline | Finance/DBA/Gateway; bez bypassa |
| DataHub search failure | read-only login, mapping, network vs missing/ambiguous customer | DBA/DataHub |
| Readiness 503 | SQL connection, migration histories, normalized flag, schema grants | DBA/API; stop rollout |
| Notifications not delivered | queued delivery, endpoint/config/identity, transient error; compare timestamps; mobile notification delay ≠ resend | Mail/API support |
| Report discrepancy | source authority, date, mapping, identifiers, capital and grouping | Finance/Risk; do not submit until reconciled |
| Missing translations | active LANGUAGES, PACKS entries, migration/cache; auth first | App admin/API |
| Session after recycle | process-local token cache lost by design; challenge central SSO; verify worker/key ring | IIS/IAM |
| JSDisconnectedException | circuit closed/reconnect; distinguish debugger first-chance exception from unhandled failure, correlate logs | Portal support |

### 17.2 Maintenance and disaster recovery

Review roles/least privilege, renew TLS/rotate secrets, review security/dependencies, audit retention, database backups and restores, approve schema migrations, monitor worker backlog and report discrepancies. DBA owns backup/restore, retention, encryption, actual RPO/RTO and restore schedule TBD; rehearse on isolated copy, compare data/sequence/migration, verify API readiness and E2E. IIS/OCP owners maintain artifacts/config, protected Data Protection keys, cert and network; restart loses in-process session by design. Disaster steps: incident declare, stop writes if needed, select approved recovery point, restore DB+compatible app, reconcile lost/duplicate transactions/notices, validate identity, reports and audit, business sign-off; retain exercise evidence. No numerical RPO/RTO invented.

## 18. User & Administrator Manuals

### 18.1 Business users

Zasebni vodič za Confluence: [Korisnički vodič](BUSINESS-USER-GUIDE-CONFLUENCE.md) i [Markdown s lokalnim vizualima](BUSINESS-USER-GUIDE.md). Ovdje je sažetak.

1. Open approved environment URL with corporate browser after HIID login. SSO should open permitted home when central ticket/session valid. If prompt/loop persist, contact support; don't share credentials.
2. Select module based on granted role. Search/filter lists; select record in list → available actions. FL: choose residency, valid identifiers, relationship basis; if UZA_PORODICA choose valid existing related person and respect fixed fields. PL: use DataHub lookup, verify matched record and GCC before save. Missing data or unavailable service report separately.
3. For edit/delete choose record, confirm change and review validation. Do not bypass locked period or dependent record warning. Review audit where authorized.
4. Verifier opens eligible record, checks information and confirms as distinct user with the shared named FL/PL role and edit permission; creator cannot verify own record.
5. Limits: select correct client/PL and active code, validate amount/date; capital: enter dated regular and supplementary value; review history/as-of.
6. Import: download latest module template, preserve headers and code values, fill using approved data, upload, review row/field errors, correct and reimport rejected records according to outcome. Do not assume file success means all rows accepted. Export current list or report only with permission; sensitivity label and storage policy apply.
7. Reports: choose date/month, generate if permitted, inspect source/provenance, reconcile and download. Not authoritative = do not submit.
8. Period: inspect status; request unlock with justification; answer clarification; wait authorized review. User role request: select requested role, enter note, submit, review status under profile.
9. Notifications: open/read; email delivery status independent. Switch active language from selector. Guide and release notes explain usage/changes. For error record module, time and trace ID, no client PII.

### 18.2 Administrators

Verify authorization before administration. Users: check unique username/email, active status, correct identity grant; editing existing email doesn't rebind subject. Role catalogue: define roles and exact permissions, review assigned users, transfer/reassign before deletion where needed; never delete/deactivate own or last admin. Review role requests and reasons, approve/reject with audit. HR role intended read-only except excluded admin/period and lifecycle notices; verify actual permissions before assignments. Manage CodeLists definitions/values; LANGUAGES enables language, LANGUAGE_PACKS changes translations; check new packs after refresh and export template. Period owner reviews unlock; administrators not automatically authorized for every business action. IT Admin release notes edit per grant; verify version/metadata. Audit and mail status restricted. For release issues follow 17; do not edit DB manually. Screenshot/evidence checklist: login home, FL/PL forms, related tree, import errors, reports and provenance, period/request status, admin role catalogue, language and audit; capture masked UAT screenshots during review (not embedded because no verified UAT UI session in this task).

## 19. Release & Change Management

development is integration target; main approved stable baseline according to repo governance; release-vX.Y.Z branch and vX.Y.Z tag represent approved commit. Semantic versioning: major incompatible, minor feature, patch fix; decide against actual bank release rules. Prefer immutable published tags; moving existing tag requires explicit owners/consumer agreement and audit, not routine. Change request captures reason, FR/UC/RULE, affected modules/schema/API/permissions, risk, test/rollback, approvals and target. PR review including tests/code scan, build version, DB deploy order, exact gateway config, secret handling and smoke acceptance. CodeQL rerun main when release merged/promoted; don't dismiss alerts based only on old date. CI builds backend release image; independent IIS ZIP and DB delivery. 
v1→v2 summary (source observed, exact release-to-release diff requires tag baselines): refactored .NET/RBI portal, authorization/identity linkage, DB normalization with compatible path, DB-only localization, import and validation, report/source provenance, read/delivery notices, controlled period/role workflow, no custom stored procedures, safe log corrections. Do not equate development commit with published tag without checking tag SHA. 
Release notes: apply migration 20261128170000_TrackReleaseNotes. CI generiše metadata payload (RelatedPartiesRegister/Tools/release-notes/image_metadata.py); DB je izvor prikaza, uključujući compatibility GET /api/release-notes. Tracked endpoints podržavaju pregled i edit poslovnog komentara uz ReleaseNotesWrite; provjera environmenta i konkurentnosti promjene ostaju obavezne. Build workflow packages Git commit metadata from the actual checkout; startup worker records it in the database according to the OCP environment. Deployment revisions are identified by version and immutable commit, and no OCP GitHub token or outbound GitHub API access is needed.

## 20. Architecture Decision Records

Status: reconstructed from code or explicit project constraint; alternatives/rationale are proposed retrospective explanation requiring owner confirmation. Context/problem → decision → consequences; status not claim historical approval beyond stated constraints.

| ADR | Context / decision | Alternatives and consequences |
|---|---|---|
| ADR-001 | Bank portal; Blazor Interactive Server/RBI libraries | SPA vs server; central API calls and no browser tokens, requires SignalR and session hosting |
| ADR-002 | Corporate auth; Keycloak OIDC + PKCE with SPNEGO central | Local credentials vs SSO; depends on central ticket/IdP config |
| ADR-003 | Gateway contract; server calls 3scale with user bearer | Direct API vs gateway; relative URI prefix and gateway mapping critical |
| ADR-004 | Legacy registry coupling; normalized layout + compatibility views/triggers | Big-bang rewrite vs compatibility; staged cutover/parity and retirement approval |
| ADR-005 | Bank prohibition; no app stored procedure; backend DML and inline triggers | Procedure call prohibited; maintain transactions, DML grants/sequence |
| ADR-006 | Sensitive token exposure; encrypted server-side cache + cookie identity | SaveTokens in cookie vs cache; less exposure but restart loses cache |
| ADR-007 | One IIS worker; persistent protected Data Protection; process-local sessions | Distributed Redis/SQL/farm unnecessary now; scale-out needs redesign |
| ADR-008 | Central text; DB LANGUAGES/LANGUAGE_PACKS | Static frontend fallback prohibited; pack version/cache, dependency on API |
| ADR-009 | Dynamic grants; database roles, identity subject binding | fixed role enum vs DB catalog; current grants checked on server |
| ADR-010 | Trace/audit and PII risks; separate business audit, structured safe operational logs | raw logs rejected; safe route templates/error and trace, restricted audit |
| ADR-011 | Durable notices; stage/events/receipts + deliveries and background worker | solely memory notifications lose state; DB volume/retention, crash window/external idempotency review |
| ADR-012 | Reports need provenance; explicit source authority and snapshots | live unrecorded export vs snapshot; finance reconciliation and storage |
| ADR-013 | Bank controlled delivery; IIS folder ZIP and OCP container release, separate DBA change | one all-in-one deployment not current contract; coordinated gates and config consistency |

## 21. Appendices & Reference Materials

### 21.1 Glossary

RPR register povezanih lica; FL fizičko lice; PL pravno lice; GCC bank reference grouping identifier (business expansion confirm); FBA regulatory reporting designation (official template/reference verify); FINREP financial reporting; OIDC OpenID Connect; SSO single sign-on; SPNEGO negotiate protocol; Kerberos ticket-based authentication; HIID corporate identity mechanism (official expansion confirm); PKCE Proof Key for Code Exchange; RBAC role-based access control; IAM identity and access management; IIS Internet Information Services; OCP OpenShift Container Platform; APIcast 3scale gateway; EF Entity Framework; DTO data transfer object; ERD entity relationship diagram; HLD/LLD high/low-level design; RACI responsibility matrix; RTM requirements traceability matrix; RPO/RTO recovery point/time objective; PII personally identifiable information; SLA service-level agreement; ADR architecture decision record.

### 21.2 Risks, technical debt and open questions

| ID | Priority | Issue / next step |
|---|---|---|
| RISK-01 | Blocker | Historical exposed Keycloak secret; IAM owner rotate and confirm purge; no value in docs |
| RISK-02 | High | UAT real SSO/gateway/token validation/callback/CA not verified in this task; execute TC-18 |
| RISK-03 | High | PROD gateway/realm/client not supplied; profile exists; obtain approval |
| RISK-04 | High | Normalized cutover state, both migration histories and grants not confirmed; DBA rehearsal |
| RISK-05 | High | No custom procedures post-migration; verify existing objects, stop obsolete writers |
| RISK-06 | High | Finance field mapping and reconciliation, approved regulator obligations/sign-off TBD |
| RISK-07 | High | Central SSO session after recycle and Data Protection key persistence verify |
| RISK-08 | High | UAT Development runtime security flags and release payload worker env mismatch |
| RISK-09 | Medium | Import/export and snapshot memory/large gateway payload; representative capacity test |
| RISK-10 | Medium | Alert thresholds, RTO/RPO, retention, classification, support contacts and SLA TBD |
| RISK-11 | Medium | Notification crash window/HTTP third-party retry/idempotency prove, retention DB growth review |
| RISK-12 | Medium | User manual screenshots, full financial mapping workbook/MSG business validation and actual role matrix not yet approved |
| RISK-13 | Medium | CodeQL active open alerts on company main/release need fresh analysis despite development fixes |

### 21.3 Reference materials and handover

- Standards: https://www.iso.org/standard/72089.html (requirements), https://www.iso.org/standard/74393.html (architecture), https://www.iso.org/standard/78176.html (quality), https://www.iso.org/standard/79429.html (testing), https://owasp.org/projects/ASVS/ (security).
- C4, BPMN/UML, BABOK, OpenAPI and ITIL methods are reference practices, not claims of certification. 
- Source baseline: https://github.com/RBBHHM/rbbh-studentskapraksa-tim1/tree/f144d447db367f5a4233929dbe911fc840c3e269 ; README, source, migrations and original requirements. Old superseded PDF is not an authority.
- Handover checklist: named owners and approval, source access and build verification, config/secrets via approved channel, actual DB schema/permissions and migration evidence, authoritative report mapping, E2E UAT+PROD smoke evidence, test/defect summary, monitoring and on-call contacts, backup restore evidence, admin training, user guide screenshots, ADR reviews and documentation baseline. Mark each complete with evidence, otherwise TBD.

### 21.4 Source inventories (supporting reference)

#### DTO field catalogue

Declared public properties from backend DTO files, grouped by file. Type includes nullable marker; DataAnnotations and service validators determine additional required, range, conditional and uniqueness rules. Positional records and inherited properties require reading referenced declarations. Exact serialized naming and OpenAPI are runtime contract.

**`DL/DTO/ApiResponse/ErrorResponse.cs`**

`Errors: List<ErrorDetail>`; `Field: string?`; `Message: string`.

**`DL/DTO/Email/EmailDto.cs`**

`From: string`; `To: string`; `Cc: string?`; `Subject: string`; `Text: string`; `AttachmentPath: string?`.

**`DL/DTO/ImportResultDTO.cs`**

`Imported: int`; `Failed: int`; `Errors: List<string>`; `Details: List<ImportIssue>`.

- `ImportIssue(int Row, string Field, string Code, string Message)`

**`DL/DTO/LegalEntity/LegalEntityDTOs.cs`**

`IsResident: bool`; `TaxNumber: string?`; `MaticniBroj: string?`; `FbaId: string?`; `Name: string`; `Matbroj: string?`; `IsLargeExposure: bool?`; `BasisOfConnection: string`; `ConnectedWithBank: bool?`; `DateFrom: DateTime?`; `DateTo: DateTime?`; `IsResident: bool`; `TaxNumber: string?`; `FbaId: string?`; `Name: string`; `MaticniBroj: string?`; `Matbroj: string?`; `IsLargeExposure: bool?`; `BasisOfConnection: string`; `ConnectedWithBank: bool?`; `DateFrom: DateTime?`; `DateTo: DateTime?`; `Status: string?`; `GccName: string?`; `Id: long`; `IsResident: bool`; `TaxNumber: string?`; `MaticniBroj: string?`; `FbaId: string?`; `Name: string`; `Matbroj: string?`; `IsLargeExposure: bool?`; `BasisOfConnection: string`; `ConnectionDescription: string?`; `ConnectedWithBank: bool?`; `DateFrom: DateTime?`; `DateTo: DateTime?`; `Status: string`; `CreatedBy: string`; `CreatedAt: DateTime`; `ModifiedBy: string?`; `ModifiedAt: DateTime?`; `VerifiedBy: string?`; `VerifiedAt: DateTime?`; `Items: List<LegalEntityDTO>`; `RequiresGcc: bool`; `Total: int`; `Page: int`; `PageSize: int`; `Id: long`; `Name: string`; `MaticniBroj: string?`; `TaxNumber: string?`; `Id: long`; `IsResident: bool`; `FbaId: string?`; `TaxNumber: string?`; `MaticniBroj: string?`; `Matbroj: string?`; `Name: string`; `RegulatoryCapital: decimal?`; `CoreCapital: decimal?`.

**`DL/DTO/Limiti/LimitDTOs.cs`**

`LegalEntityId: long`; `TipLimita: string`; `OdobreniLimit: decimal?`; `MaksimalnaOcekivanaUtilizacija: decimal?`; `RokOcekivaneUtilizacije: DateTime?`; `Komentar: string?`; `LegalEntityId: long`; `TipLimita: string`; `OdobreniLimit: decimal?`; `MaksimalnaOcekivanaUtilizacija: decimal?`; `RokOcekivaneUtilizacije: DateTime?`; `Komentar: string?`; `Id: int`; `CapitalId: long?`; `LegalEntityId: long`; `Naziv: string`; `IsResident: bool`; `FbaId: string?`; `TaxNumber: string?`; `MaticniBroj: string?`; `Matbroj: string?`; `TipLimita: string`; `OdobreniLimit: decimal?`; `MaksimalnaOcekivanaUtilizacija: decimal?`; `RokOcekivaneUtilizacije: DateTime?`; `Komentar: string?`; `RegulatorniKapital: decimal?`; `OsnovniKapital: decimal?`; `DatumKapitala: DateTime?`; `CreatedAt: DateTime`; `CreatedBy: string`; `ModifiedAt: DateTime?`; `ModifiedBy: string?`.

**`DL/DTO/RelatedPersons/FamilyMemberDTOs.cs`**

`FirstName: string`; `LastName: string`; `Residency: ResidencyType`; `JMBG: string?`; `PassportNumber: string?`; `FBAId: string?`; `ParentFamilyMemberId: long?`; `FirstName: string`; `LastName: string`; `Residency: ResidencyType`; `JMBG: string?`; `PassportNumber: string?`; `FBAId: string?`; `ParentFamilyMemberId: long?`; `Id: long`; `RelatedPersonId: long`; `FirstName: string`; `LastName: string`; `Residency: ResidencyType`; `JMBG: string?`; `PassportNumber: string?`; `FBAId: string?`; `ParentFamilyMemberId: long?`; `CreatedAt: DateTime`; `CreatedBy: string`; `ModifiedAt: DateTime?`; `ModifiedBy: string?`; `Children: List<FamilyMemberResponseDTO>?`.

**`DL/DTO/RelatedPersons/RelatedPersonDTOs.cs`**

`FirstName: string`; `LastName: string`; `Residency: ResidencyType`; `JMBG: string?`; `PassportNumber: string?`; `FBAId: string?`; `RelationBasis: string?`; `SpecialRelationBasis: string?`; `DateFrom: DateTime?`; `DateTo: DateTime?`; `IsIdentifiedStaff: bool`; `DeclarationNoFamilyMembers: bool`; `ConnectedWithBank: bool`; `SpecialRelationshipWithBank: bool`; `SpecialContract: bool`; `MalusClawback: bool`; `RelatedToPersonId: long?`; `FirstName: string`; `LastName: string`; `Residency: ResidencyType`; `JMBG: string?`; `PassportNumber: string?`; `FBAId: string?`; `RelationBasis: string?`; `SpecialRelationBasis: string?`; `DateFrom: DateTime?`; `DateTo: DateTime?`; `IsIdentifiedStaff: bool`; `DeclarationNoFamilyMembers: bool`; `ConnectedWithBank: bool`; `SpecialRelationshipWithBank: bool`; `SpecialContract: bool`; `MalusClawback: bool`; `RelatedToPersonId: long?`; `Id: long`; `FirstName: string`; `LastName: string`; `Residency: ResidencyType`; `JMBG: string?`; `PassportNumber: string?`; `FBAId: string?`; `RelationBasis: string?`; `SpecialRelationBasis: string?`; `SpecialRelationBasisDescription: string?`; `RelationBasisDescription: string?`; `DateFrom: DateTime?`; `DateTo: DateTime?`; `IsIdentifiedStaff: bool`; `DeclarationNoFamilyMembers: bool`; `ConnectedWithBank: bool`; `SpecialRelationshipWithBank: bool`; `SpecialContract: bool`; `MalusClawback: bool`; `RelatedToPersonId: long?`; `RelatedToPersonName: string?`; `RelatedToPersonJmbg: string?`; `RelatedToPersonPassport: string?`; `RelatedToPersonFbaId: string?`; `Status: RelatedPersonStatus`; `CreatedAt: DateTime`; `CreatedBy: string`; `ModifiedAt: DateTime?`; `ModifiedBy: string?`; `VerifiedBy: string?`; `VerifiedAt: DateTime?`; `FamilyMemberCount: int`; `Id: long`; `FirstName: string`; `LastName: string`; `JMBG: string?`; `PassportNumber: string?`; `RelationBasis: string?`; `DateTo: DateTime?`; `CreatedBy: string?`; `Status: RelatedPersonStatus`; `Residency: ResidencyType`; `FamilyMemberCount: int`; `IsIdentifiedStaff: bool`; `RelatedToPersonId: long?`; `CreatedAt: DateTime`; `Id: long`; `FirstName: string`; `LastName: string`; `PersonType: string`; `PersonTypeLabel: string`; `Children: List<RelatedPersonTreeNodeDTO>`; `Exists: bool`; `Field: string?`; `Message: string?`.

**`DL/DTO/Report/ReportDTOs.cs`**

`DataSource: string`; `Id: long`; `ReportType: string`; `ReportDate: DateTime`; `RegistryClients: int?`; `TotalClients: int`; `ClientsWithBreachedLimit: int`; `TotalExposure: decimal`; `CreatedBy: string`; `CreatedAt: DateTime`; `Items: List<ReportDTO>`; `Total: int`; `Page: int`; `PageSize: int`; `Id: long`; `RegulatoryCapital: decimal`; `CoreCapital: decimal`; `SupplementaryCapital: decimal`; `CapitalDate: DateTime`; `ValidTill: DateTime`; `IsActive: bool`; `ModifiedAt: DateTime?`; `RegulatoryCapital: decimal?`; `CoreCapital: decimal?`; `SupplementaryCapital: decimal?`; `ValidTill: DateTime?`; `ExpectedId: long?`; `ExpectedModifiedAt: DateTime?`; `Id: long`; `ValidTill: DateTime`; `EffectiveDate: DateTime`; `RegulatoryCapital: decimal`; `CoreCapital: decimal`; `SupplementaryCapital: decimal`; `RecordedAt: DateTime`; `RecordedBy: string`.

**`DL/DTO/Roles/AssignRoleRequestDTO.cs`**

`RoleIds: List<long>`; `RoleId: long`.

**`DL/DTO/Roles/GetRolesResponseDTO.cs`**

`Roles: List<RoleDTO>`; `Id: long`; `Name: string`; `UserCount: int`.

**`DL/DTO/Roles/RoleCatalogDTOs.cs`**

- `CreateRoleCatalogDTO( [Required, StringLength(100)] string Name, [StringLength(100)] string? DisplayName, [StringLength(500)] string? Description, [Required, MaxLength(200)] long[] PermissionIds)`
- `UpdateRoleCatalogDTO( [StringLength(100)] string? DisplayName, [StringLength(500)] string? Description, bool IsActive, [property: System.Text.Json.Serialization.JsonRequired] DateTime ExpectedVersion, [Required, MaxLength(200)] long[] PermissionIds)`
- `RoleCatalogDTO(long Id, string Name, string DisplayName, string? Description, bool IsActive, DateTime Version, long[] PermissionIds, bool IsProtected, bool IsAssignedToCurrentUser = false, bool HasReferences = false)`

**`DL/DTO/Roles/RoleRequestDTOs.cs`**

`ClientRequestId: Guid`; `DecisionId: Guid`.

- `RoleRequestDTO(long Id, string Purpose, string Status, long[] RoleIds, string[] RoleNames, string? Note, DateTime CreatedAt, DateTime? ProcessedAt, string? ProcessedBy, string? DecisionNote, int Version, string? RequesterUsername = null, string? RequesterEmail = null)`

**`DL/DTO/Sifarnici/CodeListDTO.cs`**

`ID: int`; `Kategorija: string`; `Kod: string`; `Naziv: string`; `Opis: string?`; `Aktivan: bool`; `Localization: CodeListResourceDTO?`; `KreiranDatum: DateTime`; `KreiraoKorisnik: string`; `IzmijenjenDatum: DateTime?`; `IzmijenioKorisnik: string?`; `LanguageCode: string?`; `ResourceKey: string?`; `ResourceLabel: string?`; `ResourceHelper: string?`; `ResourcePlaceholder: string?`; `ContextInfo: string?`; `Kategorija: string`; `Kod: string`; `Naziv: string`; `Opis: string?`; `Aktivan: bool`; `Naziv: string`; `Opis: string?`; `Aktivan: bool`; `Value: string`; `TotalRows: int`; `ToImport: List<string>`; `Duplicates: List<string>`; `Errors: List<string>`; `Imported: int`; `Kod: string`; `Naziv: string`; `Opis: string?`; `Name: string`; `Description: string?`; `Columns: CodebookColumnInput[]?`.

- `CodebookColumnInput(int Slot, string? Name, string? Description, int Position)`
- `UpdateCodeListDefinitionDTO(string? Description, DateTime? ExpectedModifiedAt, CodebookColumnInput[]? Columns = null)`
- `CodebookCellsRequest(DateTime? ExpectedModifiedAt, Dictionary<int, string?>? Values, bool Active = true)`
- `CodebookStatusRequest(bool? IsActive, DateTime? ExpectedModifiedAt)`

**`DL/DTO/Users/GetUsersResponseDTO.cs`**

`Users: List<UserDTO>`; `Total: int`; `Page: int`; `PageSize: int`; `Id: long`; `Username: string`; `FirstName: string`; `LastName: string`; `Email: string`; `Roles: List<string>`; `EffectivePermissions: List<string>`; `IdentityConfirmed: bool`; `IsActive: bool`; `Username: string`; `FirstName: string`; `LastName: string`; `Email: string`; `RoleIds: List<long>`; `RoleId: string?`; `IsActive: bool`.

#### Dependency injection registrations

Explicit calls extracted from host/IoC code; extension methods and factory registrations need source context.

- `RelatedPartiesRegister/IoC/DependencyContainer.cs`: `AddScoped<IRoleService, RoleService>()`, `AddScoped<RoleRequestService>()`, `AddScoped<RoleCatalogService>()`, `AddScoped<NotificationDispatcher>()`, `AddScoped<TrackedReleaseService>()`, `AddSingleton<RuntimeLocalizationCache>()`, `AddScoped<RuntimeLocalizationCatalog>()`, `AddScoped<RBBH.ConnectedParties.Localization.BackendLocalizationFilter>()`, `AddScoped<ICodeListService, CodeListService>()`, `AddScoped<IRelatedPersonService, RelatedPersonService>()`, `AddScoped<IAppUserService, AppUserService>()`, `AddScoped<IAuditService, AuditService>()`, `AddScoped<IPeriodLockRepository, PeriodLockRepository>()`, `AddScoped<IUnlockRequestRepository, UnlockRequestRepository>()`, `AddScoped<IPeriodLockService, PeriodLockService>()`, `AddScoped<PeriodWorkflow>()`, `AddScoped<IBankReferenceSource, SqlBankReferenceSource>()`, `AddScoped<ILegalEntityService, LegalEntityService>()`, `AddScoped<IFinanceMonthlySource, SqlFinanceMonthlySource>()`, `AddScoped<IReportService, ReportService>()`, `AddScoped<ILimitService, LimitService>()`, `AddScoped<ICapitalService, CapitalService>()`, `AddHttpClient<HttpApiEmailService>(client => client.Timeout = TimeSpan.FromSeconds(15))`, `AddScoped<IEmailService>(provider => provider.GetRequiredService<HttpApiEmailService>())`
- `RelatedPartiesRegister/IoC/Extensions/Authentication/AuthenticationServiceExtensions.cs`: `AddScoped<IClaimsTransformation, RoleClaimsTransformation>()`
- `RelatedPartiesRegister/IoC/Extensions/Databases/DatabaseExtensions.cs`: `AddScoped<ConnectedPartiesDbContext>(provider =>`
- `RelatedPartiesRegister/Program.cs`: `AddHostedService<RBBH.ConnectedParties.Services.AutoLockHostedService>()`, `AddHostedService<RBBH.ConnectedParties.Services.NotificationDeliveryWorker>()`, `AddHostedService<RBBH.ConnectedParties.Services.DeploymentReleaseWorker>()`
- `RelatedPartiesRegisterPortal/Api/AppApi.cs`: `AddTransient<ApplicationCultureHandler>()`, `AddScoped<ProfileRequest>()`, `AddScoped<IProfileApi, UnconfiguredProfileApi>()`, `AddScoped<IRelatedPersonsApi, UnconfiguredRelatedPersonsApi>()`, `AddScoped<ILegalEntitiesApi, UnconfiguredLegalEntitiesApi>()`, `AddScoped<ILimitsApi, UnconfiguredLimitsApi>()`, `AddScoped<ICapitalApi, UnconfiguredCapitalApi>()`, `AddScoped<IReportsApi, UnconfiguredReportsApi>()`, `AddScoped<INotificationsApi, UnconfiguredNotificationsApi>()`, `AddScoped<IAuditApi, UnconfiguredAuditApi>()`, `AddScoped<IUsersApi, UnconfiguredUsersApi>()`, `AddScoped<IPeriodApi, UnconfiguredPeriodApi>()`, `AddScoped<ICodeListsApi, UnconfiguredCodeListsApi>()`, `AddScoped<ILocalizationApi, UnconfiguredLocalizationApi>()`, `AddScoped<IRoleRequestsApi, UnconfiguredRoleRequestsApi>()`, `AddScoped<IRoleCatalogApi, UnconfiguredRoleCatalogApi>()`, `AddScoped<IReleaseNotesApi, UnconfiguredReleaseNotesApi>()`
- `RelatedPartiesRegisterPortal/Api/AppAuthorization.cs`: `AddScoped<IRbiPermissionSource, AppPermissionSource>()`
- `RelatedPartiesRegisterPortal/Platform/RBI.ApiCore/ApiClients.cs`: `AddSingleton(new RbiApiClientRegistration(name, typeof(TClient), typeof(TImplementation)))`, `AddHttpClient(httpClientName, (provider, client) =>`, `AddTransient<TClient>(provider =>`
- `RelatedPartiesRegisterPortal/Platform/RBI.ApiCore/Internal/IRbiApiLogicalRequestHandler.cs`: `AddSingleton(`
- `RelatedPartiesRegisterPortal/Platform/RBI.Authentication/IoC/Authentication.cs`: `AddScoped<RbiCookieAuthenticationEvents>()`, `AddScoped<RbiOpenIdConnectEvents>()`, `AddSingleton<IRbiTokenSessionStore, RbiDistributedTokenSessionStore>()`, `AddScoped<IRbiAuthenticationSessionContext, RbiAuthenticationStateSessionContext>()`, `AddScoped<RbiUserAccessTokenProvider>()`, `AddScoped<RbiUserAccessTokenHandler>()`, `AddSingleton<IRbiRefreshTokenClient, RbiOidcRefreshTokenClient>()`, `AddSingleton<RbiRefreshCoordinator>()`, `AddSingleton<IHostedService>(provider => provider.GetRequiredService<RbiRefreshCoordinator>())`
- `RelatedPartiesRegisterPortal/Program.cs`: `AddScoped<RuntimeResources>()`, `AddScoped<NotificationState>()`, `AddScoped<AppText>()`, `AddScoped<FileDelivery>()`, `AddSingleton(identityConfigured)`
- `RelatedPartiesRegisterPortal/Security/TokenSessionConfiguration.cs`: `AddDistributedMemoryCache()`

#### Test suite source inventory

The following test source files are reference evidence of intended coverage, not passed test results.

- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/BusinessErrorResourcesSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/CapitalHistoryHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/CapitalHistorySqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/CodeListEndpointsIntegrationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/CodeListHttpStatusTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/CodebookCsvTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/ControllerResourcesSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/BankReferenceSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/LegalConnectionBasisMigrationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/LegalEntityAuthorizationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/LegalEntityEndpointsIntegrationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/LegalEntityHttpValidationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/PhysicalIdentityConstraintSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryGccHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryGccMigrationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryReadAndChoicesHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistrySearchSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryVerificationHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryVerificationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryWorkbookHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryWorkbookSqlRoundtripTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LegalEntity/RegistryWriteSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LimitCommitAckSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LimitImportHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LimitImportSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LocalizationHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/LocalizationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/AbsoluteSessionHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/AuditProjectionHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/AuditQuerySqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/BusinessMessageEncodingTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/DatabaseReadinessSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/JwtAudienceHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/MetricsAuthorizationHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/NotificationBacklogSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/PagedUsersPerformanceSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/ProductionHostingHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/SafeDiagnosticsHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Operations/TrackedReleaseHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodAtomicHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodAtomicSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodLockCoverageHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodLockDepartmentMigrationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodLockEdgeCaseTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodOwnershipHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/PeriodOwnershipSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/PeriodLock/UnlockResponseHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Registry/RegistryAdditiveMigrationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Registry/RegistryConsolidatedReleaseSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Registry/RegistryIntegrityTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Registry/RegistryModelConfigurationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/FinanceMonthlySourceSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/FinanceConnectionOptionsTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LogoutStateTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/ReportGenerationStatusTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/RegisterFiltersTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/ReportAuthorizationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/ReportExportIntegrationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/ReportFinalizationHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/ReportFinalizationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Report/ReportHttpAuthorizationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/DatabaseUserNotificationSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/HrRelationshipNoticeTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/OpaqueSubjectSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/RoleCatalogHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/RoleCatalogSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/RoleRequestWorkflowHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/RoleRequestWorkflowSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/SubjectLinkSqlServerTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/UserProfilesHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/UserProfilesSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/UsersLastAdminSqlServerTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/UsersMutationContractHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.IntegrationTests/Tests/Users/UsersSafetyHttpTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/ApplicationAuthorizationPolicyTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/AuthenticatedActorTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/ControllerAuthorizationCoverageTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/GlobalPeriodContractTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/JwtAudienceConfigurationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/MetadataTransportTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/ProductionStartupTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/RoleClaimsTransformationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/SessionCookieContractTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Authentication/SubjectLinkAndVirtualGuestTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Constants/ApplicationAccessRolesTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Controllers/BaseResultControllerTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Controllers/ModulesControllerTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Controllers/ReportControllerTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Exceptions/FieldValidationExceptionTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Exceptions/ResultTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Exceptions/ValidationExceptionTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Extensions/EnvironmentExtensionsTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/AutoLockHelperTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/ConnectionHelperTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/ExcelImportSchemaTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/RegistryWorkbookRoundTripTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/Validators/JMBGValidatorTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/Validators/TaxNumberValidatorTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Helpers/WorkbookEnvelopeTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Localization/BusinessResourceContractTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Middleware/GlobalExceptionHandlerTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Middleware/IncludeCorrelationIDMiddlewareTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Middleware/PeriodLockCoverageTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Middleware/PeriodLockPrivacyTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Middleware/SafeRequestLoggingTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Operations/CorsConfigurationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Operations/EmailConfigurationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/RelatedPersons/ImmediateFamilyRulesTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/RelatedPersons/PhysicalImportValidationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/RelatedPersons/RelationshipTreeContractTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/CodeListServiceTests/CodeListServiceTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/EmailDiagnosticsTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/LegalEntityServiceTests/CreateLegalEntityTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/LegalEntityServiceTests/LegalImportValidationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/LimitServiceTests/LimitServiceTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/ReportServiceTests/ExcelExportTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/ReportServiceTests/ReportGenerationTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/RoleServiceTests/GetAllRolesTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Services/SummaryProjectionSqlTests.cs`
- `RelatedPartiesRegister/Tests/Backend.UnitTests/Users/CreateUserDtoValidationTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/audit-denied.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/audit.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/authorization-matrix.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/capital-read-only.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/capital.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/code-lists-denied.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/code-lists.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/legal-entities.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/legal-read-only.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/limits-read-only.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/limits.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/notifications.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/period-denied.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/period-ux.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/period.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/physical-persons.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/read-only.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/release-notes.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/reports-read-only.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/reports.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/role-catalog.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/role-requests.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/route-coverage.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/shell-profile-guide.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/theme-accessibility.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/users-denied.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/users-safety.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser/users.spec.ts`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/ApplicationCultureTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/ApplicationNavigationAccessTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/AuditApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/AuditChangeTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/AuthorizationContractTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/BankCustomerApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/CapitalApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/CapitalDraftTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/CodeListsApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/FrontendSessionConfigurationTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/FrontendSourceGuardTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/GatewayConfigurationTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/GuideContentTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/ImportFeedbackTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LegalEntitiesApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LegalEntityDraftTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LimitDraftTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LimitPickerCompositionTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LimitsApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LocalHostTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/LocalizationCompletionTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/NotificationsApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/PeriodApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/PhysicalPersonDraftTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/RegistrySearchTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/RelatedPersonsApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/ReleaseNotesApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/ReportsApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/RoleCatalogApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/RoleRequestsApiTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/StructuredBusinessErrorTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/TokenSessionConfigurationTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/UnconfiguredProxyTests.cs`
- `RelatedPartiesRegisterPortal/Tests/Web.Blazor.Tests/UsersApiTests.cs`

#### Original business source file inventory

No record-level personal or financial data copied. Mapping sheets and source files require Business/Finance approval.

- `requirements/Registar povezanih lica - prepravke 20112026.docx`
- `requirements/[Related Parties Register] Prepravke (staro - zanemariti).pdf` — superseded, do not use
- `requirements/[Related Parties Register] Prepravke.docx`
- `requirements/regulatorno izvjestavanje fajlovi/30 09 2026 registar maticni brojevi.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/Finrep_izvj_ 30 09 2026 registar maticni brojevi_uskladjivanje mapiranja_NRT_segment.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/MCH FINREP dorada FILTERI Related Parties Register.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/Mapiranje finansijskih kolona - out (1).xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/Mapiranje finansijskih podataka_finansije.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/Mapiranje finansijskih podataka_finansije_V2 ISPRAVNO.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/RE_ Izvještaji Registar.msg`
- `requirements/regulatorno izvjestavanje fajlovi/Registar povezanih lica i lica u posebnom odnosu sa Bankom_ mjesecni izvjestaj 2.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/Tabela_export_Fizicka_lica_mapiranje_1-RET risk.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/import-fizicka-lica.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/import-pravna-lica.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/predlozak-fizicka-lica.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/predlozak-pravna-lica.xlsx`
- `requirements/regulatorno izvjestavanje fajlovi/tabela export pravna lica.xlsx`

#### Documentation completion review

All planned sections 00–21 are present in this single file. Remaining verification items are intentionally open: approved role matrix, exact per-report-field signed mapping and business interpretation, live schema/permissions, infrastructure/SSO, executed UAT/security tests, screenshots and official ownership/retention/SLA. Update the same file as evidence arrives; do not silently remove TBD items or the approved scope checklist.

## Database release addendum — 2026-12-17

The operational UAT/PROD SQL checklist is maintained in
[DBScripts/deployment/README.md](../RelatedPartiesRegister/DBScripts/deployment/README.md).
UAT preserves existing data; the new AD automatic subject link is not an email
verification and requires no bulk update of LOGIN_CONFIRMED. Complete the
procedure-free and normalized registry migrations, verify parity, and retire
the physical/family legacy tables only after explicit dependency and backup approval.
A clean PROD uses the same migration contract from zero, seeds the application
catalog, provisions an approved first administrator, and requires business-approved
reference data. No demo data or UAT user records are copied.
