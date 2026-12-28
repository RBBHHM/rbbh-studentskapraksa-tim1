# Architecture Compliance Check [Registar povezanih lica]

## Registar povezanih lica

**Project category:** 
- [x] Major architecture change / defined significant local project (prijedlog klasifikacije)
- [ ] other

**Check type:**
- [ ] Quick-Check
- [ ] Solution-Check (base for Go / NoGo decision)
- [x] Design-Check

| Date of change | Changes | Author | Type | Architecture Check Performed on | Result | Next check |
|---|---|---|---|---|---|---|
| 2026-12-28 | Design-Check i Application Registration; pregled implementacije i otvorenih aktivnosti | Hana Mahmutović | Design review | Pending EA review | Proposed compliant with conditions | Prije narednog relevantnog PROD releasea |

**Involved persons/roles**

- Enis Bašagić — IT Development and Database maintenance (potvrđeno učešće).
- Hana Mahmutović — solution design, development, QA i koordinacija projekta.
- Anisa Ljumanović — Business Analyst.
- Minela Ćorić Husić — Računovodstvo i finansijsko izvještavanje, koordinator.
- Business Owner: Samra Hadzialagic Merzic.
- Application Owner: Elvira Muratovic.
- Architecture standard list (iz templatea; učešće i odobrenje nisu potvrđeni): Natasa Galijasevic (IT/enterprise architect), Adnan Nuhic (application architect), Ahmed Hasanagic (IT architect), Enis Hrnjic, Mirza Zukanovic, Anel Coko (technology architects), Biljana Pejic (data architect), Gordana Kovacevic (business architect), Emir Erkocevic (Card system architect), Bojan Ninic i Nadir Zuko (Development and maintenance of application and services), Zeljko Djakovic (Development and maintenance of Central system), Fedja Bogdanovic (IT Operations and support), Amela Rudalija (IT Controlling), Dragana Mandic (Informacijska Sigurnost), Kerim Sabljica (IT Governance), Fedja Koluder (head of IT).
- Business Owner, Delivery Manager, Data Governance/Data Owner, Finance/Risk, IAM, DBA, OCP/3scale, IIS i Application Support — imenovanje i odgovornosti za formalni sign-off potvrditi.

## 1. Summary

**Result (proposed, not formal EA approval):**
- [ ] Fully architecture compliant
- [x] Architecture compliant with conditions
- [ ] Not architecture compliant

Registar povezanih lica je interna RBBH aplikacija za centralizovano upravljanje fizičkim i pravnim licima povezanim s Bankom, kapitalom, limitima izloženosti i regulatornim izvještavanjem. Podržava verifikaciju po principu četiri oka, audit trail, kontrolu pristupa i perioda, import/export i generisanje dnevnih, mjesečnih, FBA i FINREP izvještaja. Rješenje razdvaja Blazor Interactive Server portal na IIS-u, ASP.NET Core 10 REST API na OCP-u iza 3scale gatewaya i SQL Server persistence. Centralni Keycloak omogućava OIDC/SSO; DataHub i finansijski izvori koriste se za referentne i izvještajne podatke. Portal nema direktan DB pristup. Aplikacija ne podnosi automatski regulatorne izvještaje.

### Application Registration and implementation status

| Registration attribute | Value |
|---|---|
| Official application name | Registar povezanih lica |
| Application type | Internal business web application |
| Business Owner | Samra Hadzialagic Merzic |
| Application Owner | Elvira Muratovic |
| Business Analyst | Anisa Ljumanović |
| Accounting and financial reporting coordinator | Minela Ćorić Husić |
| IT Development and Database maintenance | Enis Bašagić |
| Solution design | Completed |
| Implementation | In progress |
| UAT | Deployed — https://rpregister.cbwebuat.mbdom.rbbh |
| PROD | Deployed; business testing in progress — https://rpregister.mbdom.rbbh |
| Business Go-Live | Nakon završetka svih poslovnih zahtjeva, uključujući regulatorno izvještavanje |
| Target completion | March 2027 — tentative |
| AdoIT application ID / CM service | TBD |
| Physical deployment identifiers (IIS servers, OCP namespace, gateway API, SQL) | TBD |
| Architecture approvals | TBD |

### Remaining implementation activities

| Activity | Status |
|---|---|
| Integracija RBI Design NuGet paketa umjesto trenutnih source references | Pending |
| Refaktoring aplikativnog koda | Pending |
| Dovršetak regulatornog izvještavanja | In progress |
| Integracija s HR aplikacijom Vineto | Pending |
| Završno poslovno testiranje i aktivacija poslovne upotrebe | Pending |

Planirani završetak: mart 2027. (indikativno). Postojanje PROD deploymenta ne predstavlja poslovni Go-Live. Preostale razvojne aktivnosti nisu same po sebi odstupanja od arhitekturnih standarda.

### Conditions and follow-up activities

Rokovi su predloženi gate-ovi, ne dogovoreni datumi; vlasnike i datume potvrditi na EA review.

| ID | Condition / evidence required | Proposed owner | Gate |
|---|---|---|---|
| C1 | Aktuelna CIG i lokalna ADR provjera, formalne exceptions/approvals za .NET, IIS, SQL, OCP i gateway; plan 3scale lifecycle | EA / platform | Prije narednog relevantnog PROD releasea |
| C2 | Data lineage source-to-report, BDL Level 1, BCBS239/RDAR scope i Data Governance alignment | Data Governance / Finance / Risk | Prije regulatorne upotrebe |
| C3 | Potvrditi dostupnost tačnih presjeka, read-only runtime pristup, FBA/FINREP mapping, obuhvat i reconciliation | Finance / DBA / Business Owner | Prije regulatorne upotrebe |
| C4 | Security review, IAM/gateway/TLS, rotacija ranije izloženog credentiala, privacy/retention, role i four-eyes testovi | Security / IAM / development | Prije narednog relevantnog PROD releasea |
| C5 | UAT evidence, backup/restore, RTO/RPO, stress/performance, monitoring, rollback i immutable artifact promotion | QA / Operations | Prije narednog relevantnog PROD releasea |
| C6 | Potvrditi AdoIT/CMDB nazive, EA domains, Business Capability Map, endpoint i interface inventory | EA / Operations | Prije formalnog ACC |
| C7 | Kvantificirati EUC baseline, potvrditi migraciju i plan prestanka prethodnog XLS procesa | Business Owner | Prije cutover |
| C8 | Pregled arhitekturnog uticaja planirane Vineto integracije | HR / Data Owner / EA | Prije aktivacije integracije |

### CIG + RBBH ADR pregled po tehnologiji

Referentni ACC Kreditnog kalkulatora navodi CIG/ADR nalaze iz 2026-12-03. To je indikativna referenca, ne aktuelna provjera niti prenos odobrenja na RPR.

| Tehnologija | CIG verdict/action iz primjera ili status | RBBH ADR referenca | RPR status |
|---|---|---|---|
| ASP.NET Core 10 / C# | Primjer: CONTRADICTS_EXISTING / MB Approval; Java default ADR #171; hosting #16/#64 | RBBH-ADR-012 | C1 — provjeriti scope i approval |
| OCP on-prem | Primjer: CONTRADICTS_EXISTING / MB Approval; #16/#64 | RBBH-ADR-005 | C1 — potvrditi deployment i exception |
| 3scale | Primjer: CONTRADICTS_EXISTING / MB Approval; #89/#11 | RBBH-ADR-003 (EOL), RBBH-ADR-004 (nasljednik) | C1 — project ADR i migration plan |
| Blazor Interactive Server / IIS | Nije provjereno | TBD | C1 |
| SQL Server / EF Core | Nije provjereno | TBD | C1 |
| Keycloak / OIDC / PKCE | Nije provjereno; centralni IAM reuse | TBD | C1/C4 |
| RBI Design runtime libraries, ClosedXML, Serilog, Prometheus | Nije provjereno | TBD | C1/C4; dependency/security review |

### Agilna ciljana arhitektura / Agile target architecture

| Princip | Pitanje / objašnjenje | Usklađeno / Compliant (architecture assessment) |
|---|---|---|
| Minimize dependencies | Microservices, REST | Partially — modularni backend, REST preko gatewaya; nije skup nezavisnih microservices; SQL source coupling ostaje. |
| Omnichannel architecture | API GW, IAM, Feedzai, Countly | Partially — 3scale, Keycloak OAuth2/OIDC; interni alat, nema customer channel; Feedzai/Countly N/A prema trenutnom scope-u; direktni CBS API nije potvrđen. |
| APIs | Business areas | Yes (design) — FL/PL, kapital, limiti, reporting, administracija; gateway publication provjeriti. |
| Modernization of IT architecture | New technologies | Yes (design) — .NET 10, Blazor, container API, centralni IAM, reusable RBI libraries; CIG status C1. |
| Reduce Complexity — Use of Data HUB | Near real time ODS/ODL | Partially — read-only DataHub customer/GCC; near-real-time SLA i ODS/ODL klasifikacija nisu potvrđeni. |
| Modern integration platforms | REST, AMQ Broker/Streams | Partially — REST/3scale; SQL izvori; AMQ nije implementiran niti zahtijevan u dokumentovanom scope-u. |
| Reduce technical debt | Legacy replacement | Partially — centralizacija, reusable platform, odvojeni slojevi; prethodni XLS proces potvrđen; mjerljiva redukcija TBD C7. |
| Re-use first principle | Group components | Partially — centralni IAM/gateway i lokalne RBI runtime libraries; formalni group component status TBD. |
| Shared applications and consolidations | Shared application | Partially — zajednički interni registar za više poslovnih uloga; group-wide shared status nije potvrđen. |
| Data is shared, easily accessible Asset | Consistency, completeness, lineage | Partially — centralni SQL, validacije, role-based pristup, snapshots; potpuni lineage i Data Owner potvrda C2/C3. |
| Compatible with Data Stream and AA stream | Streaming/analytics | Gap — nema potvrđenog CDC/event stream niti AA integracije. |
| Becoming a data driven company | ODS/ODL/AA | Partially — DataHub i finansijski izvori; publishing u ODS/ODL/AA nije potvrđen. |
| KLI technical readiness | Modern + classical interface, complete dataset | Partially — REST i strukturirani XLSX/CSV export; potpuna sistemska izloženost i formalni KLI acceptance nisu potvrđeni. |
| Cloud OKRs | Cloud implementation | No / pending exception — IIS i OCP bankarsko okruženje, public cloud nije dokumentovan; C1. |

### Regulatorna usklađenost / Regulatory Compliance

| Kriterij | Pitanje / objašnjenje | Usklađeno / Compliant |
|---|---|---|
| BCBS239/RDAR | Aggregation, integrity, lineage, automation, normal/stress reporting, BDL L1 | Partially — relevantno za exposure/limits/reporting; validacije, snapshots, audit i source checks postoje; formalni scope, potpunost, lineage, stress i reconciliation C2/C3/C5. |
| EUC reduction | IT Strategy targets | Partially — centralni workflow i automatizovani obračuni smanjuju potrebu za ručnim radom; Excel ostaje za kontrolisani import/export. Prethodni XLS proces potvrđen; kvantitativni baseline i target C7. |
| Other requirements | FBA, PCI DSS, GDPR | Partially — FBA/FINREP funkcionalnost, RBAC, audit i four-eyes; regulatorni mapping i privacy review obavezni. PCI DSS nije identificiran kao relevantan (nema dokumentovanog cardholder data); potvrditi scope. GDPR/lokalni propisi: lawful basis, retention, masking, recipients i prava subjekata potvrditi. |

### Data Architecture and Integrity

Formalni alignment Delivery Managera i Business Ownera s Data Governance nije potvrđen. Checkbox označava dokumentovanu tehničku kontrolu, ne regulatorni sign-off.

- [ ] All relevant sources of risk data have been identified — poznati DataHub, registry, FINREP, daily i DPD izvori; potpuni inventar C2.
- [ ] End-to-end data lineage from source to report is defined — logički tok dokumentovan; field-level BDL i approval C2.
- [ ] Data transformations are documented and controlled — ReportService mapping i pravila dokumentovani; Finance reconciliation C3.
- [x] Data integrity validations and controls are in place — API validation, DB constraints, audit, four-eyes, period lock; efektivnost testirati.

### Data Quality and Completeness

- [ ] Full data coverage across all relevant dimensions — parcijalni obuhvat zabilježen; C3.
- [ ] Mechanisms for identifying and escalating data quality issues — greške i source checks postoje; formalni escalation workflow C2.
- [ ] Definitions of key data elements consistent across systems — customer/GCC, FBA ID, exposure, DPD, capital mapping potvrditi.

### Automation and Manual Processes

- [ ] Critical reporting flows are automated — obračun/snapshot/export automatizovani nakon korisničkog zahtjeva; potpuna end-to-end automatizacija nije potvrđena.
- [ ] Manual interventions and EUC minimized — kontrolisani import/export i ručna verifikacija; mjerljiva redukcija C7.
- [ ] Exceptions documented and covered by controls — missing source/period, invalid IDs i unauthorized writes pokriveni dizajnom; kompletan exception register C2/C3.

### Flexibility and Adaptability

- [ ] Timely ad-hoc reporting — funkcionalnost postoji; SLA i dostupnost izvora C3/C5.
- [ ] No structural changes required for regulatory demands — nije dokazano; promjene mappinga mogu zahtijevati razvoj.
- [ ] Scalable under stress and exceptional conditions — performance/stress evidence C5.

### Documentation and Oversight

- [x] Architecture documentation is up-to-date and accessible — repository baseline i Confluence documentation; formalna objava TBD.
- [ ] Impact on BCBS 239 assessed and documented — preliminarna procjena ovdje, formalni C2.
- [ ] Solution complies with current architecture principles — formalni CIG/EA review C1.

## 2. Solution Architecture

### As-Is

Po osnovu dostavljenih finansijskih i nefinansijskih podataka iz različitih organizacionih jedinica (HR, Retail, NRT Risk, Sekretarijat, Odjel pravnih poslova, Finansije i dr.), podaci su se objedinjavali u XLS formatu u skladu sa zahtjevima FBA. Cilj novog rješenja je centralizacija evidencije i obrada podataka u aplikaciji, uz kontrolisani Excel import/export. Kvantitativni EUC baseline i plan prestanka prethodnog procesa: TBD (C7). Trenutni tehnički baseline je implementirano rješenje na development commit-u navedenom u Sources; UAT i PROD verzije postoje; u PROD okruženju se provodi poslovno testiranje. Aktivna poslovna upotreba počinje nakon završetka svih zahtjeva, uključujući regulatorno izvještavanje. Solution design je završen, implementacija je u toku. Preostale aktivnosti uključuju integraciju NuGet paketa, refaktoring, dovršetak regulatornog izvještavanja i integraciju s HR aplikacijom Vineto. Planirani završetak implementacije je mart 2027. (indikativno).

### To-Be

Interni portal na IIS-u koristi Blazor Interactive Server i RBI Design runtime libraries. Browser komunicira HTTPS/SignalR; portal izvršava OIDC Authorization Code + PKCE prema centralnom Keycloak-u, uz centralni HIID/YubiKey/SPNEGO/Kerberos gdje je konfigurisan. Tokeni ostaju server-side; Secure/HttpOnly cookie i single IIS worker sa in-memory token sessions; recycle zahtijeva reauthentication. Portal šalje bearer token preko 3scale do ASP.NET Core API na OCP-u. API validira token i lokalne DB grants; identity mapping koristi IAM-managed preferred_username i subject link. Backend jedini pristupa registry DB-u, čita odobrene DataHub/finance izvore i koristi HTTP email service. EF Core, Mapster, ClosedXML, Serilog i Prometheus podržavaju persistence, mapping, workbooks i observability. Swagger je non-production. Nema application-owned stored procedures niti startup DDL na OCP-u; DB promjene su zasebno pregledane.

**Scope:** FL/PL, povezane osobe, kapital, limiti, verifikacija, period lock, daily/monthly/FBA/FINREP, korisnici/role/role requests, codebooks, localization, audit, notifications, release notes. Vineto HR integracija je preostala implementacijska aktivnost; automatsko regulatorno podnošenje nije u scope-u.

**What is being retired:** TBD; C7. **Design considerations:** C1–C8; posebno source availability, token session recycle, data privacy, gateway lifecycle i izvještajni sign-off.

### Architecture diagrams

[Editable draw.io — component, numbered interaction sequence, data flow and deployment](ARCHITECTURE_COMPLIANCE_CHECK.drawio). Importovati u Confluence draw.io macro; logički nazivi nisu potvrđeni AdoIT nazivi. Sequence je numerisani interaction flow; formalni UML lifeline prikaz može se doraditi u draw.io.

```mermaid
flowchart LR
 U[Internal user] -->|HTTPS / SignalR| P[Blazor portal / IIS]
 P <-->|OIDC / PKCE| K[Keycloak / IAM]
 P -->|HTTPS REST / bearer| G[3scale]
 G --> A[ASP.NET Core API / OCP]
 A <-->|EF Core / SQL| R[(Registry DB)]
 A -->|Read-only SQL| D[(DataHub)]
 A -->|Read-only SQL| F[(Finance sources)]
 A -->|HTTPS| E[Email service]
```

### List of Applications

| App name (logical) | New/Existing/Retired | Description | External/Internal | Deployment info | Vendor | CM service |
|---|---|---|---|---|---|---|
| RelatedPartiesRegisterPortal | Existing — implementation in progress | UI, server-side auth session, REST client | Internal | Windows IIS, single worker; UAT: rpregister.cbwebuat.mbdom.rbbh; PROD: rpregister.mbdom.rbbh; fizički server TBD | Interno | TBD |
| RelatedPartiesRegister API | New solution / implemented | Business logic, reporting, authorization | Internal | OCP container, .NET 10; namespace/host TBD | Interno | TBD |
| Registry SQL database | New solution / implemented | Registry, permissions, audit, snapshots | Internal | SQL Server; DB/server/OS TBD | Microsoft / interno schema | TBD |
| Keycloak | Existing dependency | IAM/SSO | Internal | Central IAM; host TBD | Keycloak | TBD |
| 3scale | Existing dependency | API gateway | Internal | OCP; route TBD | Red Hat | TBD |
| DataHub / finance SQL | Existing dependency | Reference and financial source data | Internal | Bank SQL infrastructure; exact hosts TBD | Interno / Microsoft | TBD |
| Email API | Existing dependency | Notification delivery | Internal | HTTP service; host TBD | TBD | TBD |

### List of APIs/microservices

Jedan modularni API deployment; navedeni route groups nisu nezavisni microservices. Type API označava predviđenu gateway exposure; stvarna publication i Swagger URL potvrditi C6. Vendor: interno. Swagger: non-production API host, exact URL TBD.

| Type | Name | Short description | Endpoint (Swagger doc) | Vendor | Dependencies |
|---|---|---|---|---|---|
| API | /api/audit-logs | Audit pregled | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/bank-reference | Customer/GCC lookup | Non-PROD Swagger; URL TBD | Interno | Registry SQL, DataHub |
| API | /api/capital | Kapital i historija | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/code-lists | Šifarnici | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/email-log | Email evidencija | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/legal-entities | Pravna lica | Non-PROD Swagger; URL TBD | Interno | Registry SQL, DataHub |
| API | /api/limiti | Limiti izloženosti | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/localization | Runtime prevodi | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/auth | Profil i permissions | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/notifications | Obavijesti | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/period-lock | Kontrola perioda | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/code-lists/dropdown | Referentni dropdown | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/related-persons | Fizička lica | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/release-notes | Release metadata | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/reports | Daily/monthly/FBA/FINREP snapshots i export | Non-PROD Swagger; URL TBD | Interno | Registry SQL, Finance SQL |
| API | /api/role-catalog | Katalog uloga | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/role-requests | Zahtjevi za uloge | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/roles | Uloge i grants | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/users | Korisnici | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |
| API | /api/verification | Four-eyes verifikacija | Non-PROD Swagger; URL TBD | Interno | Registry SQL; IAM token validation |

### List of Interfaces

R/W u CBS koloni označava samo direktni CBS pristup; nije potvrđen. SQL R/W se navodi u tehničkom opisu, ne poistovjećuje s CBS. A=ad hoc, D=daily, M=monthly, X=other; O=online, B=batch.

| New/Existing/Retired | From | To | Data | Function to CBS | Mode | Frequency | Notes | Technical description | CM service |
|---|---|---|---|---|---|---|---|---|---|
| New | Browser | Portal | UI/session | N/A | O | A | Internal | HTTPS/SignalR | TBD |
| New | Portal | Keycloak | Identity/code/token | N/A | O | A | Central IAM | HTTPS OIDC/PKCE | TBD |
| New | Portal | 3scale | DTO/bearer | N/A | O | A | No browser bearer | HTTPS REST | TBD |
| New | 3scale | API | DTO/bearer | N/A | O | A | Gateway route | HTTPS REST | TBD |
| New | API | Registry DB | FL/PL, capital, limits, roles, audit, snapshots | N/A | O/B | A/D/X | Application DB | Encrypted SQL R/W, EF Core | TBD |
| New | API | DataHub | Customer/tax/GCC reference | Not confirmed | O | A | Read-only | SQL read | TBD |
| New | API | Finance SQL | Daily calendar, exposure, FINREP, DPD | Not confirmed | O | A (D/M data periods) | User-triggered report | SQL read; exact-date source | TBD |
| New | API | Email service | Notification payload | N/A | B | X | Delivery worker ~30s | HTTP API | TBD |
| New | API/portal | Authorized user | XLSX/CSV | N/A | O | A | Controlled import/export | HTTPS file transfer | TBD |

### Data lineage and controls

Registry FL/PL identifiers, links, capital and limits + DataHub customer/GCC reference + approved finance source → server-side validation and mapping → calculation → persisted report snapshot with provenance/audit → authorized workbook → Finance/Risk reconciliation → external use only after approval. Known sources: FinRep_db.Core.Bilans_Stanja_Mjesecni and MonthlyHistory.Bilans_Stanja_Mjesecni_*; defaults.dbo.KasnjenjaPL_Dnevna for DPD; daily calendar/glava source. Exact physical server/table/column inventory and BDL L1 approval C2. FINREP exposure reference includes Bilans_exponiranost_bez_Ulaganja_sredstava_poreza + VB_Ukupno; approved date-specific mapping and units must be reconciled. Missing dates/sources are not replaced by zeros or other periods. Documented local evidence 21.12.2026 shows partial monthly coverage and daily/FBA source access blockers; not a regulatory acceptance.

### EA domains / Business Capability Map

Proposed mapping: Business Architecture — related-party management, exposure/limit monitoring, regulatory reporting; Application Architecture — registry portal/API; Data Architecture — customer reference, registry and risk/finance data; Technology Architecture — IIS/OCP/SQL/API gateway; Security Architecture — IAM, RBAC, four-eyes, audit. Official capability IDs, AdoIT names and EA domain references TBD C6.

## 3. Deviations to Overall Target Application Architecture, EA Principles, Catalogue of IT Standards for RBI Group or Technology Standards

| Deviation / gap | Architecture impact | Proposed mitigation / alternative | Status |
|---|---|---|---|
| .NET/C# vs Java default cited in example | Technology standard divergence | EA confirm applicable ADR/exception; assess approved platform alternatives | C1 open |
| On-prem IIS/OCP vs public-cloud-first cited in example | Hosting / cloud OKR | Confirm local hosting exception; evaluate approved cloud runtime subject to data/security constraints | C1 open |
| 3scale lifecycle | Gateway support and migration | Confirm RBBH-ADR-004 applicability; plan successor (Kuadrant/Connectivity Link per example), compatibility testing | C1 open |
| SQL source coupling | Availability, schema and access dependency | Read-only access, exact-date checks, source contracts; assess governed data interfaces | C2/C3 open |
| Single IIS worker/in-memory session | Reauthentication on recycle, HA constraints | Document operational limitation; evaluate approved distributed session design if required | C5 open |
| No formal lineage/reconciliation or stress evidence | Regulatory reliability | Data Governance alignment, BDL, completeness, approved mapping, stress tests | C2/C3/C5 open |
| Privacy/security evidence incomplete | Sensitive personal and financial data | Security review, credential rotation, retention, access review, audit | C4 open |

No formal escalation decision, MB approval or Go/NoGo is claimed. This is Design-Check architecture assessment; EA determines alternatives and escalation requirements.

## 4. Need for additional check?

- [x] yes
- [ ] no

Formal EA/CIG review and Data Governance/Finance/Risk assessment; security and operational readiness review before business Go-Live; repeat ACC for material HR integration or gateway/platform changes. Production promotion only after UAT approval and confirmed immutable artifact/release controls.

## Sources

- Original Architecture Compliance Check [Registar povezanih lica], six-page template, sections 1–3 and regulatory checklist.
- Example Architecture Compliance Check [Kreditni kalkulator – Pregovaračka faza], four pages; structure and indicative CIG/ADR references only.
- [Repository README at baseline](https://github.com/RBBHHM/rbbh-studentskapraksa-tim1/blob/eec4bdfba63f2f017eaa29b58b1207159a52ad7e/README.md).
- [Related Parties Register Confluence technical documentation at baseline](https://github.com/RBBHHM/rbbh-studentskapraksa-tim1/blob/eec4bdfba63f2f017eaa29b58b1207159a52ad7e/docs/RELATED-PARTIES-REGISTER-CONFLUENCE.md), especially sections 06–16, API inventory and reporting evidence.
- [Editable architecture diagrams](ARCHITECTURE_COMPLIANCE_CHECK.drawio).
- CIG, RBBH ADR register, AdoIT, CMDB, approved Business Capability Map and formal EA/Data Governance approvals: TBD.

Baseline: `eec4bdfba63f2f017eaa29b58b1207159a52ad7e`. Architecture assessment scope: solution design and implementation status. Formal EA approval: TBD.
