# Environment configuration

Use `__` for nested environment keys. Keep secrets outside Git. Backend dotenv is
loaded from its working directory: place local settings in `Backend/.env`
and run the API with `Backend` as the working directory. Running `dotnet run --project Backend/RelatedPartiesRegister.csproj` from the repository root does not load `Backend/.env`.
The Blazor frontend does not load that file. Prefer its existing user-secrets ID
for local identity credentials. See root README for seeded demo versus real app modes.

## Backend

| Variable | Purpose |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Development` allows explicit local fallbacks; Production fails closed. |
| `Database__ServerName`, `Database__Name` | SQL target. Leave both blank only for Development InMemory. |
| `Database__IntegratedSecurity`, `Database__User`, `Database__Password` | Integrated identity or SQL login. Use least privilege and trusted TLS. |
| `Database__ApplyMigrations` | Defaults false. Only in Development, set true explicitly to apply pending migrations at API startup against the configured database. Leave disabled for deployment environments. The design-time `dotnet ef` factory does not load `Backend/.env`; provide its database settings as process environment variables when using EF commands. |
| `KeycloakSettings__Enabled` | Development-only local identity when false; no seeded Admin or real SSO. Outside Development authentication must be enabled and fully configured. |
| `KeycloakSettings__Issuer` | Approved HTTPS issuer. |
| `KeycloakSettings__ClientId`, `KeycloakSettings__ClientSecret` | Backend confidential client. Required with enabled production authentication. |
| `KeycloakSettings__PublicIssuer` | Optional approved public issuer when metadata addressing differs. |
| `KeycloakSettings__Audience` | Required API access-token audience in UAT/PROD and every environment except Development. Configured values are validated in Development too. Only unconfigured Development permits the documented local exception. |
| `KeycloakSettings__AdminClientId`, `KeycloakSettings__AdminClientSecret` | Read-only exact identity lookup service account; AdminClientId is selected independently from the OIDC client (ClientId is the compatibility fallback). Never grant realm-role writes. |
| `Email__From`, `Email__SendEmailWithHtmlBodyUrl` | Approved sender and full HTML mail endpoint. Empty values select demo delivery in Development/Testing. |
| `Application__PublicUrl` | Frontend URL for email buttons and the Raiffeisen logo. Use the user-accessible HTTPS address in UAT/Production. Development defaults to https://localhost:5002. |
| `Application__MailLogoUrl` | Optional HTTPS URL for the approved email logo, accessible to recipients’ mail clients. Defaults to the logo hosted by the frontend. |
| `ReverseProxy__KnownProxies__0`, `ReverseProxy__KnownNetworks__0`, `ReverseProxy__ForwardLimit` | Actual trusted peers/CIDRs and positive hop limit. Production rejects missing trust or unrestricted networks. |
| `AllowedHosts` | Explicit application hosts; Production rejects wildcard trust. Probe Host must match. |
| `Cors__AllowedOrigins__0` | Approved browser origins only; no automatic broadening. |
| `IdentityBinding__AllowVerifiedEmailFirstLink` | Approval-gated initial identity linkage; keep false pending production reconciliation. |

### OCP diagnostics

The API writes warning/error events to the console (OCP pod logs). For a failed
request, search by the response `traceId` or `X-Correlation-ID`; the log records
the HTTP method, route template, status and `FailureCode`. Handled exceptions
also record `FailureType`, server-code `FailureSource`, and, where applicable,
`SqlNumber` or `UpstreamStatus`. Bare 401/403 responses have
`authentication.required`/`authorization.forbidden` codes. Background
notification and period-lock failures name their operation and failure category;
GitHub release-note failures name the upstream reason/status. A failed
`StageUserLifecycleNotices` call reports its SQL number while queued mail still
proceeds. Normal 2xx requests are not logged individually.

Logs intentionally exclude raw exception messages, SQL statements, request
paths with identifiers, headers, tokens and response bodies. Use the trace ID
and failure code to locate the operation; inspect database or dependency
health separately rather than enabling sensitive request logging in OCP.

### Notification delivery checks

| Committed event | Recipient and condition | Inbox / email |
| --- | --- | --- |
| Administrator creates a user (first account) | The new account's registered address; inbox is bound to the local user ID, so an unconfirmed placeholder does not expose it to an unrelated subject. | Welcome; additionally roles assigned if any non-guest roles were supplied. |
| Roles assigned, changed or all removed (including role transfer) | Affected account's registered address; only an effective role-set change generates an application notice. | Roles assigned, changed or removed; the same operation can be repeated without a new notice if the effective set is unchanged. |
| Account deactivated or reactivated | Affected account's registered address, on an actual active-state transition. | Account status notice; deactivation has no profile link. |
| Account permanently deleted | Former account's registered address. | Email only (no surviving account-bound inbox notice); no profile link. |
| Direct SQL user insert, role or active-state change, delete | Same account/address rules, after transaction commit and the next `StageUserLifecycleNotices` pass. | Same lifecycle notices; existing accounts at migration time are a baseline, not a new welcome. A rolled-back or net-zero role change produces none. |
| Access request submitted | Current eligible administration managers, at their registered addresses; only a verified token address or confirmed account address can submit. | Each reviewer gets an inbox notice and queued email; retrying the same client request ID does not create another request or notice. No managers returns 503. |
| Access request approved or rejected | Requester's recorded address (current confirmed account address when available). | Requester gets an inbox notice and queued email. Approval of a new identity also creates a welcome notice. Repeated identical decisions do not create more notices. |
| Related person added or relationship expires | Active, confirmed Human Resources users with valid addresses, subject to current HR role at delivery. | Inbox and queued email; expired relationships are staged by the background worker. |
| Release registered | Active, confirmed IT admins with release-management permission; only valid addresses receive email, and eligibility is rechecked at delivery. | Inbox and (where address is valid) queued email; registering an existing release again is a no-op. |

Lifecycle SQL triggers record committed events; the staging procedure processes up to 100 events per pass and suppresses copies already written by the application within the same SQL transaction. The worker polls every 30 seconds; a SQL staging failure logs its SQL error number separately and does not prevent dispatch of previously queued mail. SQL Server error 2812 indicates a missing stored procedure; verify the applied migration and procedure on the same database connection before treating it as an email transport error. Delivery claims are leased for two minutes, processed in batches of 50, and retried after exponential backoff up to five attempts. A transport acceptance followed by a crash before recording `DeliveredAt` can cause another send when the lease expires: this is **at-least-once**, not exactly-once mail. Monitor exhausted deliveries via `/metrics`; do not infer delivery from an inbox row.

To check a disposable SQL test database, configure `RBBH_TEST_SQLSERVER` securely and run the two focused SQL classes (`DatabaseUserNotificationSqlTests`, `NotificationBacklogSqlTests`). Confirm the deployed migration `20261130010000_TrackDatabaseUserNotifications` and its `dbo.StageUserLifecycleNotices` procedure are installed before depending on direct-SQL notices; do not copy credentials into logs. To check transport, run `EmailDiagnosticsTests` (isolated HTTP handler), inspect `/api/notifications` as the intended recipient, and inspect `/api/email-log` only in Development demo mode as that same recipient. A demo entry means **recorded**, a successful HTTP POST means **accepted by the transport**, and neither confirms arrival in a mailbox. Inbox confirmation requires recipient-side verification; test an approved mail service only with an authorized test address and inspect that test inbox separately.

### Backend module configuration

| Setting | Purpose |
| --- | --- |
| `Localization__LanguagesCodebook`, `Localization__LanguagePacksCodebook`, `Localization__DefaultLanguage` | Application-specific codebook names (defaults Languages/LanguagePacks) and default BS. No DP_ naming requirement. |
| `BankReference__Enabled`, `BankReference__ServerName`, `BankReference__Database` | DataHub settings. Defaults in backend appsettings are enabled, server `datahub` and database `kod`. The connection uses the normal database authentication settings. |
| `BankReference__User`, `BankReference__Password` | Optional temporary SQL credentials for DataHub only. Supply both. Removing both restores the normal database authentication settings for DataHub. |
| `BankReference__Customers__Table`, `BankReference__Customers__Columns__{TaxNumber,RegistrationNumber,Name}` | Overrides for `dbo.komitent` and its `porez_broj`, `matbroj` and `naziv` mappings. |
| `BankReference__Gcc__Table`, `BankReference__Gcc__Columns__{Number,Name}` | Overrides for `glava.dbo.grupekom`, `brojg` and `naziv_grupe`. |

DataHub reuses `Database__IntegratedSecurity` and, for SQL authentication, `Database__User` and `Database__Password` from the environment. The account needs SELECT access to the configured source tables. The legal entity form searches by name, registration number or tax number inside its Name field. The source column `matbroj` supplies the registration number shown in the form. When the source is enabled, saving or importing checks that value using an exact lookup. For residents without a registration number it checks an exact tax-number match and fills the registration number when found. The legacy Matbroj column remains available to existing exports and reports.

Runtime localization needs **two codebooks alongside the application's other codebooks**: supported languages (BS/EN/DE) and language packs with active, language code, resource key, label, helper and placeholder. Default migrations seed missing reference resources without overwriting existing translations. For custom names, provision the same logical contract through normal application codebook administration. New keys use lowercase semantic dot notation; existing legacy key casing remains readable. Import/export schema identifiers remain canonical compatibility values.

The backend cookie has an absolute eight-hour ceiling with no sliding extension. Realm/token expiration still applies; real eight-hour browser/refresh behavior requires frontend/Keycloak acceptance. POST logout requires the antiforgery token from the existing auth endpoint; legacy GET logout is deprecated pending coordinated consumer migration. Do not enable verified-email first-link or run a subject backfill to bypass production reconciliation.

SQL readiness requires connectivity and no pending migrations; the probe never applies DDL. Apply reviewed migrations through the approved database workflow before traffic. `/metrics` requires existing administrative read permission; live/ready status probes remain anonymous. Real alert thresholds and authenticated scrape integration belong to deployment owners.

See the [backend contract](../BACKEND-FRONTEND-CONTRACT-V1.md) for DTOs/statuses and the [current backend matrix](../BACKEND-FINALIZATION.md) for tested scope and external dependencies.

## Frontend Blazor

| Variable | Purpose |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | Local Development permits signed-out startup; Production requires authentication. |
| `Apis__BaseUrl` | Real backend origin. A blank value gives unavailable clients, not a working register. |
| `Authentication__Authority` | Approved HTTPS Keycloak realm. |
| `Authentication__ClientId`, `Authentication__ClientSecret` | Confidential frontend client, configured together with Authority. |
| `AllowedHosts` | Approved frontend hosts, consistent with ingress/probe requests. |

Production authentication requires an approved registered shared `IDistributedCache`
and persisted/protected Data Protection keys. Environment variables alone do not
register that infrastructure. Local Development cache is not the production solution.
Frontend proxy trust must also be approved and integrated for the real ingress.

## Production boundary

For UAT/PROD, obtain the API audience from the realm owner and configure
`KeycloakSettings__Audience` through deployment configuration. The access token
sent to this API must contain that value in its `aud` claim (a single value or
one member of an audience array). Configure the realm/client audience mapper
accordingly. A missing/wrong audience is rejected with401; missing API audience
configuration prevents startup outside Development. Do not disable validation to
work around a mapper mismatch.

This API audience is distinct from the OIDC confidential client ID. The existing
authorization-code/PKCE login, issuer/signature/lifetime validation and OIDC ID-token
audience validation remain in place. Local signed-token HTTP tests exercise the
API bearer handler; actual realm login, mapper output and token forwarding must
still be verified against the approved UAT/PROD Keycloak configuration.

Production requires real SQL, Keycloak audience/claims/redirects, `email_verified`,
subject-link backfill approval, trusted CA chains and mail delivery verification.
Do not enable first-link fallback or relax validation to bypass those checks.
Deployment prerequisites remain in [production readiness](../PRODUCTION-READINESS.md).

Na stranici **Regulatorno izvještavanje** arhiva prikazuje zapise s bankovnim finansijskim izvorom. Raniji lokalni zapisi ostaju u bazi. Izbor mjeseca popunjava se iz dostupnih FinRep presjeka za završene mjesece i po prvom otvaranju bira najnoviji. Mjesečni izvještaj i FBA Excel koriste isti izbor perioda. Nakon uspješnog generisanja stranica pokazuje vrstu, datum, broj klijenata i dugme za ponovno preuzimanje sačuvanog Excela.

Regulatorno generisanje traži uključene izvore u backend `appsettings`. Kada izvor nedostaje ili za period nema aktivnih verifikovanih lica, stranica prikazuje razlog i nema novog zapisa u arhivi. Pristup arhivi FinRep potvrđuje dostupnost perioda. Dnevni presjek, obavezne finansijske kolone i FBA presjek DPD-a provjeravaju se pri obračunu.

### Dnevni DataHub izvještaj

| Varijabla | Namjena |
| --- | --- |
| `FinanceDaily.Enabled` | Uključuje DataHub obračun iz backend `appsettings`. |
| `FinanceDaily.Database` | Početna DataHub baza dnevnog obračuna. U dostavljenoj konfiguraciji koristi se `glava`. |
| Izvještajni datum | Prethodni kalendarski dan. Obrada je dostupna kad je današnji dan (UTC) u `glava.dbo.RBBH_Kalendar` označen s `Izvjestavanje = 1` i postoji odgovarajući presjek za izvještajni datum. |

Dnevni obračun koristi server i način autentikacije iz `FinanceMonthly.ConnectionString`, početnu bazu iz `FinanceDaily.Database` i valutu iz `FinanceMonthly.Currency`. Mjesečni obračun, lista FinRep perioda i FBA koriste početnu bazu iz `FinanceMonthly.ConnectionString`. Konekcija mora imati pravo čitanja nad `glava.dbo.RBBH_Kalendar`, `glava.dbo.analstanja`, `glava.dbo.kontplan` te FinRep šifrarnicima navedenim ispod.

Dnevni obračun koristi aktivna, verifikovana lica s važećim periodom povezanosti i povezuje matični broj pravnog lica ili JMBG fizičkog lica s dnevnim presjekom stanja. Evidencija bez potvrđenog ključa za povezivanje zaustavlja generisanje. Za generisanje i preuzimanje DataHub izvještaja potrebna su postojeća prava pregleda fizičkih i pravnih lica uz prava za izvještaje.

Sažetak i Excel nastaju iz istog sačuvanog obračuna. Stavke po partiji koriste redoslijed finansijskih kolona iz V2 mapiranja, kao i interni mjesečni izvještaj. Samo kada je `DailyCoreDateColumn` prazan, obračun čita `analstanja` za jedinstveni `datumP` na naredni kalendarski dan nakon izvještajnog datuma. Izvještajni datum ostaje referenca za obuhvat registra. Ako presjek nedostaje ili postoji više vremena presjeka za taj dan, generisanje se zaustavlja. Saldo je zbir razlika `dindug - dinpot` za konta po FinRep mapiranju iz kontnog plana. Nedostajući iznosi na obuhvaćenim stavkama zaustavljaju generisanje. Mjesečni obračun primjenjuje klasifikaciju 720 iz FinRep arhive. Status prekoračenja koristi jednoznačne lokalne limite u BAM-u i ukupnu izloženost po pravnom licu.

Za lokalno pokretanje preko Visual Studija razvojni profil primjenjuje `FinanceMonthly.TrustServerCertificate` iz `appsettings.Development.json`, u skladu s DataHub postavkom za lokalni rad. Osnovni `appsettings.json` zadržava provjeru certifikata servera. Ako čitanje i dalje ne uspije, log backend procesa prikazuje operaciju i `SqlNumber`, prema kojem se može utvrditi uzrok.

Ako dnevni log prijavi `Daily analstanja snapshot missing`, provjerite današnju oznaku obrade i vrijeme presjeka u `analstanja`. `docs/configuration/CHECK-DAILY-REPORT-DATES.sql` vraća te datume bez podataka o klijentima. Datum presjeka drugog dana ne treba koristiti dok nije potvrđeno kojem izvještajnom danu pripada.

### FinRep šifrarnici i Core bilansi

`FinanceMonthly.UseRegisterFilters=true` uključuje čitanje `FinRep_db.Dimensions.FiltersCatalog` i `DimensionFilters` za alias `Related Parties Register`. Za svako generisanje šifre se čitaju jednom. `FilterColumns` povezuje naziv filtera s direktnom kolonom V2. Za ostale filtere svaka šifra mora pripadati istoj poznatoj koloni V2. Ista šifra unutar kolone broji se jednom. Za preklapanje 1120101 i 1120103 u grupama Investments i OtherNon-FinancialAsset obračun staje samo ako obuhvaćeno lice ima nenultu stavku sporne šifre u traženom periodu. Ostali konflikti, nepoznata šifra bez mapiranja ili nedostajuća komponenta zaustavljaju obračun. FBA iz sirovih stavki koristi isti katalog uz vlastiti izbor bruto komponenti.

[Provjera](FINREP-REGISTAR-PROVJERA.sql) vraća strukturu, šifre i tekstualne datume oba bilansa. U konfiguraciji su `FinanceMonthly.DailyCoreDateColumn` i `FinanceMonthly.MonthlyCoreDateColumn` postavljeni na `Datum` (varchar). Postavka `FinanceMonthly.SingleCoreSnapshot=true` pretpostavlja jedan objavljeni datum po Core tabeli, prema provjeri od 11.12.2026. Čita se jedan red, a obračun uvijek filtrira po tačnom datumu. Ako Core počne čuvati više datuma, postaviti vrijednost na `false` da bi svi periodi bili vidljivi. Ključevi Registra šalju se kao jedan JSON parametar bez imena klijenata. Za SQL upite potreban je OPENJSON u početnim bazama konekcija. Prihvata yyyyMMdd, yyyy-MM-dd, d.M.yyyy sa ili bez završne tačke i ISO datum s vremenom u ponoć. Nečitljiv datum i višestruki zapisi istog datuma u različitim formatima zaustavljaju izbor presjeka. Prazne postavke zadržavaju opisani dnevni izvor i mjesečnu arhivu. Core čita samo izvještajni dan. Ako ga nema, dnevni obračun staje, a mjesečni traži arhivu za tačan kraj mjeseca. Greška pristupa se ne preskače. WCV je izostavljen i pri preuzimanju starih internih izvještaja. Sačuvani podaci se ne mijenjaju.

### Interni mjesečni izvještaj po partiji

Za interni mjesečni export po partiji postavi `FinanceMonthly.InternalByParty` na `true` u odgovarajućem backend `appsettings` fajlu. Za odabrani mjesec aplikacija prvo traži presjek za posljednji dan mjeseca u Core bilansu, a potom u FinRep arhivi. Ovaj obračun čita sirovu mjesečnu arhivu s kolonama `Maticni_broj`, `Partija`, `Finrep_BS`, `FBA_BS` i `saldo`. Koristi istu DataHub konekciju i potvrđenu valutu `BAM`. Datum izvještaja je posljednji dan odabranog mjeseca.

Excel prikazuje finansijske kolone iz mapiranja V2 ISPRAVNO, identifikaciju klijenta i partiju. Za vanbilansne kolone primjenjuje izuzetak `720`. Nedostajući finansijski iznosi, FBA klasifikacija na vanbilansnom redu ili partija za uključenu stavku zaustavljaju generisanje.

Za pregled i generisanje potrebne su dozvole za izvještaje i pregled fizičkih i pravnih lica. Sačuvani izvještaji s ranijim izvorom podataka i dalje koriste njihov Excel format. Interni mjesečni izvještaj i predložak za dostavu FBA koriste različite rasporede i formule.

### FBA mjesečni Excel

Na stranici **Izvještaji** odaberi godinu i mjesec i klikni **FBA Excel**. Fajl se sačuva kao poseban mjesečni izvještaj i može se ponovo preuzeti iz arhive. Generisanje i preuzimanje zahtijevaju dozvole za izvještaje i pregled fizičkih i pravnih lica.

Sekcija `FinanceMonthly` u `Backend/appsettings.json` sadrži DataHub konekciju s Windows autentikacijom, valutu BAM, nazive izvornih kolona i pravilo imenovanja arhive. Uz postojeću shemu i prefiks, aplikacija učitava čitljive FinRep tabele čiji datum u nazivu odgovara posljednjem danu završenog mjeseca. Novi presjeci se pojavljuju pri ponovnom otvaranju stranice Izvještaji.

Development profil uključuje finansijske izvore. Windows račun koji pokreće backend mora imati pravo čitanja FinRep arhive i `defaults.dbo.KasnjenjaPL_Dnevna`. U drugim okruženjima izvore uključi u odgovarajućem backend `appsettings.<okruženje>.json`. Za posebno odobreno odstupanje od šeme imenovanja postojeća postavka `FinanceMonthly.MonthlyTables` podržava pojedinačno alternativno mapiranje. Za agregirani izvor koristi prazni `AmountColumn` i podesi `BalanceColumn` i `OffBalanceColumn`.

Ako si ranije dodala `FinanceMonthly__…` u svoj `.env` ili u varijable okruženja, ukloni te unose jer imaju prednost nad `appsettings`. Nakon izmjene ponovo pokreni backend.

- DPD je najveći `Dani` za fizička, odnosno najveći `DaniPrag` za pravna lica, na tačan datum kraja mjeseca. Ako za konkretno lice nedostaje vrijednost, DPD ostaje prazan. Ako nedostaje cijeli presjek, generisanje se zaustavlja.
- ID / FBA se preuzima iz registra i prikazuje samo za nerezidente. Ako nerezident nema matični broj odnosno JMBG koji se može koristiti za finansijski izvor, vlasnik podataka treba konfigurirati potvrđenu vezu u `FinanceFba:NonResidentFinancialKeys:FL:<FBA-ID>` ili `FinanceFba:NonResidentFinancialKeys:PL:<FBA-ID>`. Vrijednost je ključ prepoznat u FinRepu i DPD izvoru. Klijentske veze pripadaju zaštićenoj konfiguraciji, izvan repozitorija. Bez potvrđene veze generisanje se zaustavlja.
- Oznake koje registar pravnih lica ne vodi ostaju prazne. Kolona „Regulatorno izvještavanje“ koristi bruto komponente iz potvrđenog mjesečnog izvora.


### Lifecycle worker i SQL greška 229

U bazi registra provjeriti efektivno pravo korisnika pod kojim se backend zaista spaja. Prijava u SSMS drugim korisnikom ne provjerava to pravo.

```sql
SELECT DB_NAME() AS DatabaseName, USER_NAME() AS DatabaseUser,
       HAS_PERMS_BY_NAME(N'dbo.StageUserLifecycleNotices', N'OBJECT', N'EXECUTE') AS CanExecute;
```

Ako je rezultat `0` i korisnik servisa treba pokretati staging, administrator baze dodjeljuje pravo samo na proceduru, koristeći postojeću namjensku ulogu ili korisnika backenda: `GRANT EXECUTE ON OBJECT::dbo.StageUserLifecycleNotices TO [naziv_uloge_backenda];`. Ako je rezultat `1`, provjeriti objekat naveden u punoj SQL grešci i njegove zavisnosti. Rezultat `NULL` traži provjeru baze, migracije i vidljivosti procedure. Worker provjerava staging ponovo nakon pet minuta za 229 ili 2812. Obrada već pripremljenih obavijesti ide u redovnom ciklusu.

Lokalni frontend koristi `Apis:BaseUrl`. Standardni Visual Studio backend profili `http` i `https` oba slušaju i na `http://localhost:5000`. Ako se tri klijenta istovremeno žale na mrežu ili timeout bez HTTP statusa, provjeriti je li backend pokrenut, odgovara li na tom URL-u i postoji li lokalni override. IIS Express koristi zaseban port.
