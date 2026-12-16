# RBBH Related Parties Register

Register of related parties (individuals, legal entities, limits, capital, regulatory reports) for Raiffeisen Bank Bosnia and Herzegovina.
A Blazor Server frontend and an ASP.NET Core API on .NET 10. Keycloak provides identity; application permissions live in the database.
The API is the authority for user safety, period locking, validation and report persistence.

Start with the local setup and deployment sections below.

## Contents
- [Architecture](#architecture)
- [Repository layout](#repository-layout)
- [Running locally](#running-locally)
- [Configuration](#configuration)
- [Authorization](#authorization)
- [Database](#database)
- [Testing](#testing)
- [Build, delivery and operations](#build-delivery-and-operations)
- [Release blockers](#release-blockers)
- [Requirements and coverage](#requirements-and-coverage)

## Architecture
```text
Browser -> Blazor Server (RelatedPartiesRegisterPortal) -> HTTPS JSON -> ASP.NET Core API (RelatedPartiesRegister) -> EF Core -> SQL Server
                |                                          |
                +------------- Keycloak (OIDC) ------------+
```
- **Portal** renders the screens and tracks UI state. Business rules are validated again by the API; hiding a menu entry is never a security control.
- **API** applies business rules, authorization, period locks and audit. It is the only component that reaches the database.
- **Keycloak** issues tokens. The frontend sends the bearer token to the API, which validates signature and claims.
- **Account linkage** matches a unique active local record on a verified Keycloak email for its first subject link; later email changes never rebind it. Reconcile production identities and rotate any previously exposed credentials before granting access.
- **Code lists** (`CodeLists`, `CodeListDefinitions`) supply every dropdown and multi-select. Business option lists must not be hardcoded: a guard test fails the build when a literal option or a new static business list appears.
- **Localization**: application text and enabled languages are read exclusively from the `LANGUAGE_PACKS` and `LANGUAGES` database codebooks through the localization API. Missing resources remain keys (or the last successfully loaded pack for the same language is kept on refresh failure). Historical BS/EN/DE contract fixtures live under `RelatedPartiesRegisterPortal/Tests/Fixtures/Localization` and are not deployed.
- **Errors** are returned as safe `ProblemDetails` with a trace ID; technical detail goes only to the log. Logs carry correlation IDs and must never contain tokens, passwords or client secrets.

## Repository layout
```text
RelatedPartiesRegister/        RelatedPartiesRegister.csproj and .slnx: API, services, persistence
  DBScripts/              reviewed database SQL scripts and historical changes
  Tests/                  unit and integration test projects
  Tools/                  security, release-notes and reporting utilities
RelatedPartiesRegisterPortal/  RelatedPartiesRegisterPortal.csproj and .slnx: screens and API clients
  Platform/               vendored RBI runtime libraries
  Tests/                  unit and browser tests, fixtures and performance tools
requirements/ original binary specifications (including explicitly superseded material)
.github/    supplied build, CodeQL and OCP deployment workflows
```
The RBI libraries are tracked source under `RelatedPartiesRegisterPortal/Platform` and referenced through `ProjectReference`; no RBI package feed is needed.
Vendored source revision and integrity receipts remain in `RelatedPartiesRegisterPortal/Platform/SOURCE.md` and `SOURCE-MANIFEST.json`; retain third-party notices when packaging or modifying the runtime.

## Running locally
Prerequisite: .NET SDK 10.
Each application has its own `nuget.config`. The backend EF tool manifest lives in `RelatedPartiesRegister/.config`; run `dotnet tool restore` from that directory before using `dotnet ef`. With no root `global.json`, select an installed .NET 10 SDK when building locally.

```powershell
dotnet restore RelatedPartiesRegister/RelatedPartiesRegister.slnx
dotnet build RelatedPartiesRegister/RelatedPartiesRegister.slnx
dotnet test RelatedPartiesRegister/RelatedPartiesRegister.slnx
dotnet restore RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx
dotnet build RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx -p:UseDistinctBrowserHostAssemblyName=true
```

**A. Isolated browser-test host (no SQL, Keycloak or mail).** BrowserHost lives under `RelatedPartiesRegisterPortal/Tests`, uses test-only data and a synthetic identity, listens on loopback only and is never deployed.
```powershell
$env:BROWSER_FIXTURE_ROLE = "admin"   # admin | gost | kapital | PL | limiti | FL
dotnet run --project RelatedPartiesRegisterPortal/Tests/Web.Blazor.BrowserHost/Web.Blazor.BrowserHost.csproj --no-launch-profile
```
Open http://127.0.0.1:5273/app.

**B. Real application.** Create an ignored `RelatedPartiesRegister/.env` with `KeycloakSettings__Issuer`, `KeycloakSettings__ClientId`, `KeycloakSettings__ClientSecret`, `Database__ServerName`, `Database__Name`, `Email__From` and `Email__SendEmailWithHtmlBodyUrl` (secrets securely, not in Git). Start the API with `RelatedPartiesRegister` as the working directory so dotenv loads it. Tracked appsettings and launch profiles do not contain Keycloak credentials:
```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
cd RelatedPartiesRegister
dotnet run --project RelatedPartiesRegister.csproj --no-launch-profile --urls http://localhost:5000
```
The API requires SQL Server and a configured HTTP mail transport in every environment. Startup never applies migrations or seeds a real database unless `Database__ApplyMigrations=true` is explicitly set in Development.
In a second terminal point the frontend at the API and set the identity client through user-secrets (never in tracked files):
```powershell
$p = "RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.csproj"
dotnet user-secrets set "Apis:BaseUrl" "http://localhost:5000" --project $p
dotnet user-secrets set "Authentication:Authority" "<realm url>" --project $p
dotnet user-secrets set "Authentication:ClientId" "<client id>" --project $p
dotnet user-secrets set "Authentication:ClientSecret" "<client secret>" --project $p
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project $p --no-launch-profile --urls http://localhost:5080
```
Opening any `/app` page signed out goes straight to the Keycloak login form. Blank identity settings give a signed-out host; they do not enable a login bypass.

## Configuration
Use `__` for nested environment keys. Secrets stay outside Git. The backend loads `RelatedPartiesRegister/.env`; the frontend does not (use user-secrets).

**Backend**

| Variable | Purpose |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Development` permits explicit local tooling; SQL, mail and Keycloak remain required. |
| `Database__ServerName`, `Database__Name` | SQL target. Required in every environment. Partial configuration is rejected. |
| `Database__IntegratedSecurity`, `Database__User`, `Database__Password` | Integrated identity or SQL login. `Encrypt=true` is always on; `TrustServerCertificate` only in Development. |
| `KeycloakSettings__Issuer`, `__PublicIssuer`, `__ClientId`, `__ClientSecret` | Keycloak authentication is always required. Issuer, client ID and secret are mandatory; issuer must be HTTPS outside local loopback. |
| `KeycloakSettings__Audience` | Required API access-token audience outside Development (distinct from the OIDC client id). |
| `Localization__LanguagesCodebook`, `__LanguagePacksCodebook`, `__DefaultLanguage` | Canonical codebook identifiers (must match `LANGUAGES` and `LANGUAGE_PACKS`); default language `BS`. |
| `BankReference__Enabled`, `BankReference__ServerName`, `BankReference__Database` | DataHub defaults are configured in backend appsettings with customer and GCC table mappings. Authentication reuses the `Database__*` settings. |
| `FinanceMonthly__Enabled`, `__ConnectionString`, `__CustomerKeyColumn`, `__Currency`, `__BalanceColumn`, `__OffBalanceColumn`, `FinanceMonthly:MonthlyTables` | Approved monthly finance source for regulatory reports. Disabled means snapshots are labelled non-authoritative. |
| `KeycloakSettings__AdminClientId`, `__AdminClientSecret` | Only where the Keycloak administration lookup is used. |
| `Email__From`, `Email__SendEmailWithHtmlBodyUrl` | Approved sender and full HTML mail endpoint, required in every environment. Test projects supply isolated transports. |
| `Application__PublicUrl` | Frontend URL for email buttons and the logo. Use the user-accessible HTTPS address in UAT/Production. Development defaults to https://localhost:5002. |
| `ReverseProxy__KnownProxies__N`, `__KnownNetworks__N`, `__ForwardLimit`, `AllowedHosts` | Production requires explicit trusted peers or bounded CIDRs, a positive hop limit and non-wildcard hosts. |
| `Cors__AllowedOrigins__N` | Approved browser origins only. |

**Frontend**

| Variable | Purpose |
| --- | --- |
| `Apis__BaseUrl` | Backend origin (HTTPS, ending in `/`). Blank gives unavailable clients. |
| `Authentication__Authority`, `__ClientId`, `__ClientSecret` | Keycloak realm and the confidential client. Configure together. |
| `AllowedHosts` | Approved hosts, consistent with the ingress and probes. |

Production authentication also needs a registered shared `IDistributedCache` and persisted Data Protection keys; environment variables alone do not provide them. Both hosts run with `TZ=Europe/Sarajevo`, listen on 8080 behind approved TLS termination and need the enterprise CA chain.
For IIS, publish and zip the frontend with its tracked `appsettings.json` unchanged. On the IIS server, set `Apis__BaseUrl`, `Authentication__Authority`, `Authentication__ClientId` and `Authentication__ClientSecret` as process environment variables (for example through an administrator-managed IIS configuration outside the deployed ZIP), then recycle the application pool. Do not copy development user-secrets to IIS or put the client secret into the ZIP or tracked `appsettings.json`. ASP.NET Core loads environment variables after JSON; user-secrets are available only in Development. Check sign-in and API connectivity after deployment; publishing alone does not validate server configuration. The shared session-provider prerequisite above still blocks production authentication until implemented.

## Authorization
- Roles and permissions are database data, not code. Roles (`admin`, `FL`, `PL`, `kapital`, `limiti`, `gost`) can be combined; every signed-in person without an explicit role is a Guest with read-only access.
- Permissions follow the pattern `<AREA>_<ACTION>`: `FL_*`, `PL_*`, `LIMITI_*`, `KAPITAL_*` (VIEW, CREATE, EDIT, DELETE), `LISTS_VIEW`, `ADMINISTRATION_VIEW`, `ADMINISTRATION_MANAGE`. The frontend gates screens by permission; the API re-checks every endpoint (401 unauthenticated, 403 forbidden, 423 period locked).
- Four-eyes principle: the person who entered a record cannot verify it. The verify button is disabled for the author with an explanatory tooltip.
- Administrators cannot deactivate or delete themselves or remove the last active administrator.
- Identity binding uses the Keycloak subject; email and username changes are handled through the application user record.

## Database
SQL Server is the only persistent provider. Production never creates the schema, migrates or seeds data at startup. Development can explicitly opt in to pending migrations with `Database__ApplyMigrations=true`; it is disabled by default.
`RelatedPartiesRegister/DL/Persistence` and EF migrations define the active schema for users, roles, code lists, audit, individuals, legal entities, related people, limits, capital, period locks, notifications and reports. The SQL scripts in `RelatedPartiesRegister/DBScripts` are reviewed delivery artifacts, not automatic production migrations.

1. From `RelatedPartiesRegister`, restore the local EF tool with `dotnet tool restore`, change the EF model and add a migration: `dotnet ef migrations add <Name> --project RelatedPartiesRegister.csproj --startup-project RelatedPartiesRegister.csproj`.
2. Run backend unit and integration tests; check the migration on a copy or an empty database.
3. Generate an idempotent script for exactly one change (`dotnet ef migrations script --idempotent`). DML runs inside a transaction with `TRY/CATCH`, `ROLLBACK` and `THROW`. Reviewed scripts are kept in `RelatedPartiesRegister/DBScripts/changes/`.
4. Submit the script through the central `rbbh-coredb-microsvcdb-cac` repository: branch from `UAT`, put the file in `schema/tables/`, `schema/DML/` or the matching object folder, open a PR to `UAT`, then create the GitHub Issue from the template (script link, PR, `db_name`, `Depend`, reason, deploy order, rollback). Move it to `GO-UAT` once the PR is merged and checked, verify in `QA`, then `GO-LIVE` and `Close`. DBA contact: `it-dba@raiffeisengroup.ba`.
5. The OCP application never runs DDL. Update the database before or together with the API release; record row counts before and after data migrations.

Data sources for lookups: the bank database server `bosnadb\HEAD` provides `kod.dbo.komitent` (`porez_broj`, `matbroj`, `naziv`) and `glava.dbo.grupekom` (`brojg`, `naziv_grupe`).

Local SQL: configure `Database__ServerName`, `Database__Name` and `Database__IntegratedSecurity=true` for an approved test database in the process environment and run `dotnet ef database update` from `RelatedPartiesRegister`. The EF design-time factory does not load `.env`; launching the API from that directory with `Database__ApplyMigrations=true` is an alternative for an approved Development database. The application language-pack cache is invalidated when migrations update `LANGUAGE_PACKS` and advance its definition version.

## Testing
```powershell
dotnet build RelatedPartiesRegister/RelatedPartiesRegister.slnx -c Release -p:RunAnalyzers=true
dotnet test RelatedPartiesRegister/RelatedPartiesRegister.slnx -c Release --no-build
dotnet build RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx -c Release -p:UseDistinctBrowserHostAssemblyName=true
dotnet test RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.slnx -c Release --no-build -p:UseDistinctBrowserHostAssemblyName=true
cd RelatedPartiesRegisterPortal/Tests/Web.Blazor.Browser; npm ci; npx playwright install chromium
$env:BROWSER_FIXTURE_ROLE = "admin"; npm test      # repeat for gost, kapital, PL, limiti, FL
```
- `Web.Blazor.Tests` (xUnit) covers API clients, models, validation, localization and the source guards.
- `Web.Blazor.Browser` (Playwright, workers=1, retries=0) covers role gates, mutations, validation, BS/EN/DE language switching, light and dark Axe, keyboard use and 375px layouts, once per role on the isolated BrowserHost.
- BrowserHost and the deployed frontend have the same default output assembly name; build the frontend solution with `UseDistinctBrowserHostAssemblyName=true`.
- Backend SQL tests need `RBBH_TEST_SQLSERVER` pointing at a disposable server without an initial catalog; they create and drop their own databases. Never point tests at production. Skipped tests are not passes.
- Manual testing stays for visual design, real Keycloak login, e-mail content and generated report content.

## Build, delivery and operations
```powershell
$publish = Join-Path $env:TEMP 'RelatedPartiesRegisterPortal-publish'
dotnet publish RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.csproj -c Release -o $publish
docker build -f RelatedPartiesRegister/Dockerfile -t rbbh-api:local .
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath "$publish.zip" -Force
```
- The three supplied workflows are `build-and-push-artifact.yaml`, `codeql.yml` and `deploy-to-ocp.yaml`. The backend image build uses the repository root as its Docker context and `PROJECT_PATH=RelatedPartiesRegister`. The CodeQL build uses `SOLUTION_PATH=RelatedPartiesRegister.csproj` and `NUGET_CONFIG_PATH=nuget.config`. The frontend is **not** deployed by these workflows: publish it for IIS, package the published contents as a zip, and install with approved IIS configuration and HTTPS bindings.
- Configure GitHub environment variables `PROJECT_PATH=RelatedPartiesRegister`, `SOLUTION_PATH=RelatedPartiesRegister.csproj`, `NUGET_CONFIG_PATH=nuget.config`, `IMAGE_NAME`, `ARTIFACTORY_REGISTRY`, `ARTIFACTORY_REPOSITORY`, `ARTIFACTORY_USERNAME`, `OCP_SERVER`, `OCP_PROJECT_NAME` and `DOTNET_VERSION`. Configure `ARTIFACTORY_TOKEN` and `OCP_TOKEN` as secrets. The supplied deploy workflow does not inject API settings or secrets into a new deployment; provision its runtime environment and trusted CA before rollout. Do not treat a successful image build as proof of a working API.
- Health: `/health/live` (process only) and `/health/ready` (SQL connectivity, 503 on failure). Probe hosts must be in `AllowedHosts`. After a rollout also verify TLS and redirects, sign-in and permissions, deep links, notifications and the database state; an HTTP 200 alone is not enough.
- Logs are structured with correlation IDs. `/metrics` must be reachable only through an approved network or auth policy. Alerting should cover error rate, database or Keycloak unavailability, failed migrations and report-generation failures.
- The API exposes `/metrics` independently of a scrape configuration. Configure any approved Prometheus scraper externally with the required authorization; the obsolete local `prometheus.yml` was not wired into deployment.
- Routine maintenance: security updates, controlled migrations, database backup, audit-log review, secret rotation, periodic role and permission review.

The supplied build workflow publishes a backend image on `release*` pushes or manual dispatch. The frontend IIS publish and test commands above must be run separately; the supplied workflows do not run the test suites.

## Localization and versioned Release Notes

Manage enabled languages in **LANGUAGES** and edit translations in
**LANGUAGE_PACKS**. An enabled language with a supported two- or three-letter
culture code appears in the application's language selector without adding a
frontend JSON file. Missing entries fall back to the configured default
language and then to packaged resources. The packaged translations support
startup and API outages.

Apply migration `20261129143000_LocalizeUserFacingBackendText` to seed the
remaining frontend and backend display resources in BS, EN and DE. Existing
entries are preserved. Background email uses `Localization__DefaultLanguage`
and resolves its text when delivered. Workbook headers that identify import
columns form part of the supported Excel formats.
Registry and limit Excel exports and import templates provide dropdowns for
residency, yes/no fields and active codebook *codes* (including relationship
bases and limit types), not their long descriptions. The lists are stored on
a hidden worksheet and cover
at least the first 5,000 data rows (and all existing exported rows); Excel
blocks values outside the lists when entered interactively. Imports still
validate values server-side, including pasted data. Generated reports offer
dropdowns for their fixed person-type and FBA yes/no columns; unconstrained
and calculated fields remain unchanged. Excel exports use Amalia and a title
above the column headers; capital export includes current and historical
periods rather than only the current value. Imports accept both titled
workbooks and the previous single-header-row format.
The relationship-basis and limit-type selectors in the application also
display their short codes; codebook names remain available as descriptions.
Dropdown columns have a distinct header color and a prompt on selection.
Excel shows the selection arrow only when an editable data cell is selected;
the arrows in the header row are table filters. Download a new workbook after
restarting the backend to pick up changes to the generator. If your
organization requires an Excel sensitivity label, select one and enable
editing before filling a downloaded template.

The app shows the generated commit list and an editable comment in **Release
Notes**. Assign the **IT Admin** role to active, confirmed users who should
receive in-app and email reminders. IT Admin and the system administrator can
edit notes. The IT Admin role adds only `RELEASE_NOTES_MANAGE` to the normal
application baseline. Older GitHub Releases remain accessible on the same page.
Apply migration `20261128170000_TrackReleaseNotes` before enabling ingestion.
The three supplied workflows do not create or submit release events. Ingestion
requires an approved external caller for `/api/release-events` and a protected
`ReleaseNotes__IngestToken` of at least 32 characters. The retained utilities
under `RelatedPartiesRegister/Tools/release-notes` can prepare or preview event
payloads but do not deploy anything by themselves.

The optional Lighthouse utility audits application routes on mobile and desktop.
Artifacts contain Lighthouse HTML/JSON, per-route diagnostic reports and a CSV
for comparison. Reports include TTFB, FCP, LCP, Speed Index, TBT, CLS, request
count, transfer size, the five largest downloads and scored findings. Existing
default-fixture budgets remain enforced. The manual `populated` dataset measures
representative lists without mixing them into the default thresholds. Run it
with `LIGHTHOUSE_DATASET=populated` using
`RelatedPartiesRegisterPortal/Tests/performance/lighthouse.sh` and the loopback fixture host running.
Production SQL, DataHub and Keycloak latency require deployed measurements.

The admin Playwright matrix includes the same route inventory at desktop and
375 px mobile widths, with populated list fixtures. Run these checks separately;
the supplied image-build workflow does not execute them.

## Release blockers
| Severity | Item |
| --- | --- |
| BLOCKER | A Keycloak client secret was committed in an earlier version of `RelatedPartiesRegisterPortal/appsettings.json`. Tracked configuration is now blank, but the value remains in Git history. The authorized owner must rotate it in Keycloak and confirm that distributed copies are purged. History rewrite and rotation need explicit approval. |
| BLOCKER | The frontend host has no approved shared session provider (`IDistributedCache`, shared Data Protection keys); production authentication fails closed until one is registered. |
| HIGH | Proxy trust for the frontend must be bound from deployment configuration; replica, resource and rollout values need owner approval. Real SQL, Keycloak audience and redirects, mail and CA chains are untested against production. |
| MEDIUM | Exports are unbounded and held in memory (imports are limited to 10 MB / 5,000 rows); measure under load before sizing pods. |

## Requirements and coverage
Original binary specifications are retained in `requirements/`; the older PDF is superseded. For current code-level contracts use the API controllers, frontend clients and tests as the source of truth. Changes normally begin on `development`; validate the backend and frontend solutions and test the six browser roles before promotion. The supplied workflows do not generate release notes or run browser tests.
