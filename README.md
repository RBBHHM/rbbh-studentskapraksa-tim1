# RBBH Related Parties Register

Register of related parties (individuals, legal entities, limits, capital, regulatory reports) for Raiffeisen Bank Bosnia and Herzegovina.
A Blazor Server frontend and an ASP.NET Core API on .NET 10. Keycloak provides identity; application permissions live in the database.
The API is the authority for user safety, period locking, validation and report persistence.

Start with the local setup and deployment sections below.

## Contents
- [Architecture](#architecture)
- [Repository layout](#repository-layout)
- [Service and endpoint inventory](#service-and-endpoint-inventory)
- [Business rules](#business-rules)
- [Keycloak, 3scale and IIS request flow](#keycloak-3scale-and-iis-request-flow)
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
Browser <-- HTTPS / SignalR --> IIS / Blazor Server (RelatedPartiesRegisterPortal)
                                 |---- OIDC --> Keycloak
                                 +---- HTTPS Bearer --> 3scale --> OCP / ASP.NET Core API
                                                                    |---- EF Core --> SQL Server
                                                                    |---- DataHub / finance sources
                                                                    +---- HTTP email
```
- **Portal** renders the screens and tracks UI state. Business rules are validated again by the API; hiding a menu entry is never a security control.
- **API** applies business rules, authorization, period locks and audit. It is the only component that reaches the database.
- **Keycloak** issues tokens. The frontend sends the current user bearer token via 3scale, and the API independently validates signature, issuer and expiry; it enforces a configured API audience or, when none is configured, checks the signed Keycloak access-token claims `azp` (the configured client ID) and `typ=Bearer`.
- **Account linkage** matches the IAM-managed, non-user-editable AD/HIID `preferred_username` from a validated access token to a unique active local account on first access; no email verification or Keycloak Admin API. The actual subject is linked automatically; later username/email changes do not rebind an established subject. Keep directory-managed username claims unique and non-editable. Reconcile production identities and rotate any previously exposed credentials before granting access.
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
  Api/                    typed API clients and permission adapters
  Components/             Razor pages, layout, forms and scoped UI state
  Security/               host identity configuration
  Deployment/             Environment-specific publish settings
  Properties/PublishProfiles/  Visual Studio IIS UAT and PROD folder publish profiles
  Platform/               vendored RBI runtime libraries
  Tests/                  unit and browser tests, fixtures and performance tools
requirements/ original binary specifications (including explicitly superseded material)
.github/    supplied build, CodeQL and OCP deployment workflows
```
The RBI libraries are tracked source under `RelatedPartiesRegisterPortal/Platform` and referenced through `ProjectReference`; no RBI package feed is needed.
Vendored source revision and integrity receipts remain in `RelatedPartiesRegisterPortal/Platform/SOURCE.md` and `SOURCE-MANIFEST.json`; retain third-party notices when packaging or modifying the runtime.

## Service and endpoint inventory

### Technology and responsibilities

- Backend: ASP.NET Core 10 controllers, dependency injection, EF Core SQL Server, Mapster mappings, ClosedXML import/export, Serilog, Prometheus metrics and Swagger outside Production. DTOs in `DL/DTO` define the API boundary; entities, mapping and persistence live in `DL`. Scoped business services enforce the domain rules, authorization, validation and audit independently of the UI.
- Frontend: Blazor Interactive Server, Razor components and source-referenced RBI libraries: DesignSystem (UI), Hosting (health/forwarded headers), ApiCore (transport/results), Authentication (OIDC/cookie/token sessions), Authorization (permissions), Forms (form validation) and Localization (culture). The application does not access SQL, DataHub or Keycloak Admin directly. Both application hosts use Serilog; never log credentials, token payloads, request bodies or registry PII.
- The 15 typed clients share the configured gateway base URI, scoped bearer token handler and current UI culture. Reports and CodeLists retain the existing 30-second request deadline; others retain 15 seconds. Redirects and upstream cookies are disabled. Profile reads coalesce only while overlapping; completed reads are refreshed so changed permissions are not permanently cached.
- Runtime translation packs are loaded per circuit (two-minute freshness and 30-second retry); backend cache keys include the database codebook definition version. API failures use safe structured error information and trace IDs.

| Module | Portal API client | Backend route prefix | Business service(s) |
| --- | --- | --- | --- |
| Identity and profile | ProfileApi | api/auth/profile, api/auth/modules | ApplicationIdentityResolver, RoleClaimsTransformation |
| Physical persons and family | RelatedPersonsApi | api/related-persons, api/verification/physical-person | RelatedPersonService, ImmediateFamilyPolicy |
| Legal persons, GCC and customers | LegalEntitiesApi | api/legal-entities, api/bank-reference, api/verification/legal-person | LegalEntityService, SqlBankReferenceSource |
| Limits | LimitsApi | api/limiti | LimitService, LegalEntityService |
| Capital | CapitalApi | api/capital | CapitalService, CapitalHistory |
| Reports | ReportsApi | api/reports | ReportService (FBA, FINREP, workbooks), SqlFinanceMonthlySource |
| Users and assignments | UsersApi | api/users, api/roles | AppUserService, RoleService, UsersMutationBoundary |
| Role catalogue | RoleCatalogApi | api/role-catalog | RoleCatalogService, AdministrationGrants |
| Access requests | RoleRequestsApi | api/role-requests | RoleRequestService, RoleRequestMail |
| Periods | PeriodApi | api/period-lock | PeriodLockService, PeriodWorkflow, PeriodLockRepository, UnlockRequestRepository |
| Codebooks | CodeListsApi | api/code-lists | CodeListService, CodebookDefinitions, CodebookCsv |
| Runtime localization | LocalizationApi | api/localization | RuntimeLocalizationCatalog, BackendLocalizationFilter |
| Audit | AuditApi | api/audit-logs | AuditService, BusinessAudit |
| Notices | NotificationsApi | api/notifications | NotificationDispatcher, HttpApiEmailService, UserAccountNotices, HrRelationshipNotices |
| Release notes | ReleaseNotesApi | api/release-notes | TrackedReleaseService |

The API retains backend authentication, modules and email-log endpoints. A missing portal consumer does not make a published API endpoint unused; check external consumers before removal.

### Background services

- **AutoLockHostedService:** performs the 08:00 server-local check for the last working day of the month; no retroactive missed check on restart. Align the timezone to Europe/Sarajevo.
- **NotificationDeliveryWorker:** 30-second loop for lifecycle staging, queued email/in-app notifications, expired relationships and backlog metrics. Lifecycle staging uses a transactional SQL batch in the backend, not a custom stored procedure. Queued deliveries continue if staging fails.
- **DeploymentReleaseWorker:** registers the release metadata packaged with the deployed API image and retries transient database failures. A legacy `ReleaseNotes:DeploymentPayload` override remains supported. See release-note configuration below.

## Business rules

- **Physical persons:** validate residency-specific JMBG/passport/FBA IDs, duplicate checks, relationship tree and family links. Immediate-family rules constrain dependent field values and reject invalid relationships. Imports apply backend rules, not just Excel validation.
- **Legal persons:** enforce residency-specific tax/FBA identifiers, uniqueness and GCC requirements; verify bank customer identifiers and name using the approved DataHub reference mapping. Missing/ambiguous customers and source outages are distinct errors; deletion checks dependent records.
- **Limits:** linked legal entity/customer identifiers, active codebook limit types, paginated search, as-of views, Excel import/export.
- **Capital:** dated current and historical capital, including supplementary capital; used by reporting.
- **Reports:** daily/monthly registry and regulatory reports, generated snapshots, per-client/all-client exports, FINREP and FBA logic. Configured source availability is explicit; a non-authoritative snapshot is not a confirmed regulatory report. Generation is a write; reading/downloading is separately authorized.
- **Verification:** current database grants, actor provenance, four-eyes principle, period lock and concurrency checks apply at the API. User and role management enforce uniqueness and self/last-admin safety; role deletion may require transfer/reassignment.
- **Period management:** period middleware prevents forbidden mutations; unlock requests support review, rejection, request for information and responses, audit and notices.
- **Imports/exports:** registry and limits use Excel templates with row/field validation; codebooks use CSV with validation/dry-run and partial-import options. Use current templates and DTOs as the precise contract. Workbook dropdowns are not security controls.
- **Codebooks/localization:** database definitions, values and active language packs control dropdowns and runtime translations. Migration seed resources and test fixtures are not frontend fallback catalogs.
- **Audit and notifications:** change/actor metadata, safe trace IDs, access lifecycle and relationship/business notices. Never log secrets or sensitive registry payloads.

## Keycloak, 3scale and IIS request flow

1. Browser connects to the public HTTPS IIS site. Blazor Interactive Server uses SignalR (prefer WebSockets).
2. Protected pages challenge Keycloak directly, not 3scale. Corporate HIID/YubiKey desktop sign-in and browser SPNEGO/Kerberos are handled by the central Keycloak server using its configured SSO keytab; neither IIS portal nor the ZIP contains the keytab. With an eligible Kerberos ticket or Keycloak SSO session, an OIDC challenge should complete without password entry, subject to bank authentication policy. Register exact public IIS callbacks `https://<portal-host>/signin-oidc` and `https://<portal-host>/signout-callback-oidc` on the approved confidential client. Authorization Code + PKCE is used; Keycloak must return access/refresh tokens and expiry. Scopes are openid, profile, email, roles and offline_access.
3. The portal encrypts and caches tokens server-side. The Secure HttpOnly cookie has an absolute eight-hour lifetime; token refresh occurs before expiry. Browser JavaScript does not receive access/refresh tokens. The approved single-IIS-worker mode keeps token sessions only in process memory. On recycle, the old session is rejected and the browser challenges Keycloak again. Multiple workers would require a shared session/key store and an approved affinity/concurrency plan.
4. The portal calls relative API routes with the current user's Bearer token, Accept-Language and correlation ID. Example (not a real bank address): with `https://gateway.example.test/related-parties/` the profile route becomes `https://gateway.example.test/related-parties/api/auth/profile`. The trailing slash preserves the prefix. Do not append `api/` to the base unless the gateway intentionally expects another api segment.
5. 3scale must map all used methods and paths to the correct backend, forward the original authorization header and strip/rewrite only its own prefix so the API receives `/api/auth/profile`, etc. The portal does not add a separate application key or gateway-specific header; if the product requires one, clarify the contract before extending the client.
6. The backend validates signature, issuer and expiry, plus the configured API audience or the client-bound access-token checks; identity is linked to local grants. 401 indicates missing/invalid auth; 403 denied permission; 404 may indicate route mismatch; 423 locked period. JSON or file response travels back through the gateway. A gateway redirect/HTML login is not a valid API response.
7. Browser-to-backend CORS is normally irrelevant: this is a server-side API call. Keep direct-browser origins restricted. Check DNS, firewall, enterprise CA chain, proxy trust, gateway upload/response limits and SignalR separately.

Smoke test from the real IIS host for each environment: OIDC discovery and token endpoint; public callback; profile through 3scale; authorized list; prohibited mutation; XLSX import and export; correlation ID reaching backend logs; access-token refresh and logout; rejection of invalid/expired token; app-pool recycle/reconnect. Perform write tests only in approved test records. A successful build is not a live gateway test.


## Running locally
Prerequisite: .NET SDK 10.
Each application has its own `nuget.config`. The backend EF tool manifest lives in `RelatedPartiesRegister/.config`; run `dotnet tool restore` from `RelatedPartiesRegister` before using `dotnet ef`. With no root `global.json`, select an installed .NET 10 SDK when building locally.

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
dotnet user-secrets set "Apis:BaseUrl" "http://localhost:5000/" --project $p
dotnet user-secrets set "Authentication:Authority" "<realm url>" --project $p
dotnet user-secrets set "Authentication:ClientId" "<client id>" --project $p
dotnet user-secrets set "Authentication:ClientSecret" "<client secret>" --project $p
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet dev-certs https --trust
dotnet run --project $p --no-launch-profile --urls https://localhost:5002
```
Opening any `/app` page signed out challenges Keycloak directly; when central SPNEGO/Kerberos SSO is available, the challenge completes without manual credentials. Blank identity settings give a signed-out host; they do not enable a login bypass.

## Configuration
Use `__` for nested environment keys. Secrets stay outside Git. The backend loads `RelatedPartiesRegister/.env`; the frontend does not (use user-secrets).

**Backend**

| Variable | Purpose |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Development` permits explicit local tooling; SQL, mail and Keycloak remain required. |
| `Database__ServerName`, `Database__Name` | SQL target. Required in every environment. Partial configuration is rejected. |
| `Database__IntegratedSecurity`, `Database__User`, `Database__Password` | Integrated identity or SQL login. `Encrypt=true` is always on; `TrustServerCertificate` only in Development. |
| `KeycloakSettings__Issuer`, `__PublicIssuer`, `__ClientId`, `__ClientSecret` | Keycloak authentication is always required. Issuer, client ID and secret are mandatory; issuer must be HTTPS outside local loopback. |
| `KeycloakSettings__Audience` | Optional dedicated API access-token audience (distinct from the OIDC client ID). Remove the legacy variable for Data Products-compatible mode; the signed token must then have `azp` equal to `KeycloakSettings__ClientId` and payload `typ=Bearer`. If provided, the audience must match the token. |
| `Localization__LanguagesCodebook`, `__LanguagePacksCodebook`, `__DefaultLanguage` | Canonical codebook identifiers (must match `LANGUAGES` and `LANGUAGE_PACKS`); default language `BS`. |
| `BankReference__Enabled`, `BankReference__ServerName`, `BankReference__Database` | DataHub defaults are configured in backend appsettings with customer and GCC table mappings. A complete `BankReference__User` / `BankReference__Password` read-only credential override takes precedence; otherwise the main `Database__*` login is used. Partial override makes reference lookups unavailable. |
| `FinanceMonthly__Enabled`, `__ConnectionString`, `__CustomerKeyColumn`, `__Currency`, `__BalanceColumn`, `__OffBalanceColumn`, `FinanceMonthly:MonthlyTables` | Approved monthly finance source for regulatory reports. Disabled means snapshots are labelled non-authoritative. |
| `Email__From`, `Email__SendEmailWithHtmlBodyUrl` | Approved sender and full HTML mail endpoint, required in every environment. Test projects supply isolated transports. |
| `Application__PublicUrl` | Frontend URL for email buttons and the logo. Use the user-accessible HTTPS address in UAT/Production. Development defaults to https://localhost:5002. |
| `AllowedHosts` | ASP.NET Core host filtering; use approved backend host names in deployed environments. No application-specific ReverseProxy configuration is required. |
| `Cors__AllowedOrigins__N` | Approved browser origins only. |

### Finance SQL login (daily, monthly, FINREP and FBA)

The backend uses **SQL Server username/password authentication** for all finance
sources (not Windows/AD integrated authentication). Supply the complete approved
connection string through the existing OCP Secret environment variable
`FinanceMonthly__ConnectionString` (local development: ignored `.env`):

```text
Server=<approved server>;Database=<approved database>;User ID=<SQL login>;Password=<secret>;Integrated Security=False;Encrypt=True
```

Do not commit or log credentials, and do not reuse the main registry login unless
it is explicitly approved for these read-only finance sources. The checked-in
finance server/database defaults do not contain credentials. An incomplete
connection string fails before opening a SQL connection. Even a legacy
`Integrated Security=True`/`Trusted_Connection=SSPI` flag is normalized to
false when complete SQL credentials are supplied. Non-SQL authentication modes
are rejected. The existing 5-second connection deadline and encrypted
`TrustServerCertificate=True` compatibility policy remain unchanged; installing
a trusted SQL Server certificate and enforcing identity validation is a separate
security improvement.

After deploying the backend, exercise period discovery, daily calendar and
daily FINREP, monthly FINREP and FBA (exposure plus overdue-days source). If
opening a connection fails, look for `Finance SQL connection failed` and use
the operation, category, configuration reason, SQL error numbers, socket/native
codes and trace ID. Categories are best-effort; an unclassified SQL error
requires further investigation from the pod/DBA. Never log raw exception
messages, connection strings, passwords, or token values. The existing report
error codes and query deadlines are unchanged. No Dockerfile, DB migration or
frontend change is required. SQL-backed finance integration tests require an
approved disposable SQL Server connection using SQL login credentials.

**Frontend**

| Variable | Purpose |
| --- | --- |
| `Apis__BaseUrl` | Local API or HTTPS 3scale origin/path prefix, ending in /. Blank is permitted only on the local Development host; API clients remain unavailable. |
| `Authentication__Authority`, `__ClientId`, `__ClientSecret` | Keycloak realm and the confidential client. Configure together. |
| `AllowedHosts` | Approved IIS hostname, consistent with TLS bindings and probes. |
| `Deployment__Target` | UAT/PROD marker stamped into published JSON; activates deployed URL and identity validation even for Development/UAT. |
| `AuthenticationSession__Mode` | SingleWorker for the confirmed standalone IIS installation; stamped in publish ZIP. Local unmarked Development may omit it. |

### Environment mapping and IIS ZIP

The supplied OCP workflow uses ASPNETCORE_ENVIRONMENT=Development for UAT and Production for PROD. Local development is also Development, but is not the same security boundary. Explicitly verify the chosen JWT validation mode, TLS, AllowedHosts and database targets for UAT too. Like Data Products, the backend does not register custom forwarded-header middleware or require ReverseProxy environment variables. 3scale and the OCP router remain infrastructure components. The frontend keeps the standard RBI.Hosting defaults for IIS. Direct backend OIDC redirects (outside the supported portal flow) must be verified separately if used. For the existing UAT client without a dedicated API audience mapper, remove `KeycloakSettings__Audience` from the OCP Secret/Deployment when rolling out this backend. Verify the actual access-token claims without exposing the token, then verify the protected API through 3scale. No portal rebuild or Keycloak mapper is required for this change if the existing access token has the expected claims. A dedicated API audience remains the stronger resource-binding control; client binding is not equivalent. Never turn on automatic migrations in shared UAT or use Development for PROD.

**Preferred UAT delivery: Visual Studio folder publish (no script).**

1. Open `RelatedPartiesRegisterPortal.slnx` and right-click the portal project, **Publish** → **UAT**. The committed profile `Properties/PublishProfiles/UAT.pubxml` uses Release, framework-dependent .NET 10 and IIS runtime environment Development (UAT).
2. Before the first publish, copy `Deployment/UAT/appsettings.local.example.json` to `Deployment/UAT/appsettings.UAT.local.json` and fill the approved current Keycloak client secret. The private file is Git-ignored, and the whole Deployment folder is excluded from normal build/publish globs. Never reuse the previously exposed secret; rotate it through the authorized Keycloak owner.
3. The UAT profile includes the checked-in non-secret settings in the published `appsettings.json`: 3scale base URL `https://related-parties-register-product-3scale-apicast-production.apps.ocp4test2.mbdom.rbbh/related-parties-register/` (the trailing slash is intentional), Keycloak UAT realm `https://keycloak-test-rhsso.apps.ocp4test2.mbdom.rbbh/auth/realms/rbbh`, client ID `c1fc0fe1`, AllowedHosts=`rpregister.cbswebuat.mbdom.rbbh`, Deployment:Target=UAT, and SingleWorker sessions. Confirm the realm/client are still active with the identity owner. The local private file is published as `appsettings.Development.json`; a missing file fails publish, and a missing secret or invalid host fails application startup.
4. Click Publish, inspect `bin/Publish/UAT/` for `DATA_CORE.dll`, `web.config`, both appsettings files and static assets, and ZIP the **contents** of the folder. This does not alter local debugging or user-secrets. This ZIP contains the confidential client secret in a server-only configuration file; only distribute via the approved internal IIS deployment channel with restricted access, never commit/upload it to an ordinary artifact repository, email it or place it under wwwroot. Prefer a server-provisioned `Authentication__ClientSecret` when policy permits instead of a secret-bearing ZIP. Environment variables override JSON.
5. PROD: select the committed `PROD` Visual Studio profile. Copy `Deployment/PROD/appsettings.example.json` to ignored `appsettings.PROD.local.json`, then enter the approved PROD 3scale base URL, Keycloak realm and client ID. The PROD host is prefilled; keep ClientSecret empty and configure `Authentication__ClientSecret` through the approved IIS secret mechanism. Do not reuse UAT settings. Publish to `bin/Publish/PROD/` and zip its contents manually. The legacy PowerShell publish utility has been removed.

IIS administrator: verify `ASPNETCORE_ENVIRONMENT=Development` for UAT or `Production` for PROD; check for stale environment-variable overrides. Install the .NET 10 Hosting Bundle/ASP.NET Core Module, proper HTTPS binding, WebSocket support and approved key-storage permissions. Root-path hosting is assumed (`<base href="/">`); a virtual directory requires explicit path-base and callback testing. Keycloak must allow the public portal redirect URI (`https://rpregister.cbswebuat.mbdom.rbbh/signin-oidc`) and post-logout redirect (`https://rpregister.cbswebuat.mbdom.rbbh/signout-callback-oidc`) for the correct confidential client. User-secrets and the SSO keytab must never be placed in the ZIP.

**IIS session contract:** one IIS server and one worker per environment (confirmed deployment topology). The UAT profile includes `AuthenticationSession:Mode=SingleWorker`. For other manual deployments set `AuthenticationSession__Mode=SingleWorker` explicitly; missing/unknown modes fail startup outside unmarked local Development. The application registers a process-local IDistributedCache before RBI Authentication, with no Redis, SQL tables or other infrastructure. Access and refresh tokens remain encrypted server-side, not inside the browser cookie. The eight-hour absolute session, secure non-sliding cookie, PKCE and scoped bearer refresh logic are unchanged.

Configure a dedicated app-pool identity for each environment, Maximum Worker Processes = 1, and persistent IIS-managed Data Protection keys (Load User Profile = True and setProfileEnvironment = true, or the administrator-provisioned protected registry). See [Microsoft IIS Data Protection guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/iis/advanced?view=aspnetcore-10.0#data-protection). Verify key persistence/DPAPI protection under the actual app-pool account; never put key-ring files in the ZIP. The application sets a stable Data Protection application name scoped to the deployment target. Avoid simultaneous overlapping workers during recycling if seamless request routing is expected. A recycle/restart intentionally loses token sessions and interactive circuits: the old cookie is rejected and Keycloak SSO can sign the user in again if its session/ticket is valid. Multi-worker/farm deployment is unsupported in this mode; it requires approved shared session storage, key protection, SignalR affinity and refresh coordination. Portal readiness does not prove gateway or identity availability.

DataProducts-refactoring is the reference for using existing IIS cookie/OIDC infrastructure without extra services. Unlike its SaveTokens=true approach, this portal retains the protected server-side RBI token store; do not copy access/refresh tokens into the authentication cookie.


## Authorization
- Roles and permissions are database data, not code. Roles (`admin`, `FL`, `PL`, `kapital`, `limiti`, `HR`, `IT_ADMIN`, `gost`) can be combined; eligible authenticated identities without an explicit role receive the Guest baseline; inactive identities do not.
- Permissions follow the pattern `<AREA>_<ACTION>`: `FL_*`, `PL_*`, `LIMITI_*`, `KAPITAL_*` (VIEW, CREATE, EDIT, DELETE), `CODE_LISTS_VIEW`, `ADMINISTRATION_VIEW`, `ADMINISTRATION_MANAGE`. The frontend gates screens by permission; the API re-checks every endpoint (401 unauthenticated, 403 forbidden, 423 period locked).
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

Data sources for lookups: the configured DataHub server provides customer and GCC table mappings. Use the environment-approved read-only account; the main database account may not have reference-data permissions.

Local SQL: configure `Database__ServerName`, `Database__Name` and `Database__IntegratedSecurity=true` for an approved test database in the process environment and run `dotnet ef database update` from `RelatedPartiesRegister`. The EF design-time factory does not load `.env`; launching the API from that directory with `Database__ApplyMigrations=true` is an alternative for an approved Development database. The application language-pack cache is invalidated when migrations update `LANGUAGE_PACKS` and advance its definition version.

### December 2026 normalized registry migration

The main ConnectedPartiesDbContext owns the historical migration contract. RegistryMigrationContext is an isolated design-time context with separate `__RegistryMigrationHistory` and explicitly supplied `REGISTRY_MIGRATION_CONNECTION_STRING`. RegistryReadContext is a read-only parity tool, not production DI. RegistryCompatibilityDbContext redirects existing registry CRUD to compatibility views and write triggers when `Database:UseNormalizedRegistry=true`. The normalized model separates individuals, typed relationship links and migration maps, preserving legal identity references and allocating IDs through sequences.

- Registry migration sequence: `20261215160000_AddRegistrySchema`, `20261215161000_AddRegistryCompatibility`, `20261215163000_OptimizeRegistryWrites`. SQL resources are embedded in the API project.
- Review `DBScripts/changes/20261215-registry-additive-rehearsal.sql`, `20261215-registry-complete-cutover.sql`, `20261215-registry-ef-migration-payload.sql` and read-only `20261216-registry-cleanup-preflight.sql`. Rehearse on a copy; stop legacy writers for coordinated cutover; verify both migration histories, mapping/count/value parity, graph validation, sequences, triggers and permissions. Do not execute both equivalent EF and standalone SQL migrations.
- **Database policy (2026-12-17): no application-defined stored procedures.** Views and triggers are allowed. Main migration `20261217100000_RemoveUserNoticeStoredProcedures` installs self-contained role-notice triggers and removes the two former notice procedures. Registry migration `20261217101000_RemoveRegistryGraphProcedure` installs inline graph checks in the compatibility triggers and drops the former graph procedure. Both are forward-only policy changes; a rollback must not recreate prohibited objects. Fresh migration paths and the consolidated SQL release use the same procedure-free definitions.
- **Runtime permissions:** no application-specific `EXECUTE` grant is required. Retain the usual approved table/view SELECT/INSERT/UPDATE/DELETE access and sequence permissions. In particular, lifecycle staging directly reads/deletes `USER_NOTICE_EVENTS` and `USER_NOTICE_APP_RECEIPTS`, inserts into `NOTIFICATIONS` and `NOTIFICATION_DELIVERIES`, and uses `NotificationsIdSequence` (UPDATE permission on the sequence or its schema). SQL Server's built-in `sys.sp_getapplock` remains for transaction-scoped concurrency; its default database principal is `public`, not an application-defined procedure. Built-in system commands in DBA scripts are not application-owned objects. Do not grant broad EXECUTE or DDL to the runtime account. Verify effective DML access with the actual UAT/PROD identity.
- Stop old API/background writers before the approved migration; old binaries still call the removed staging procedure. For legacy-only mode apply only the main context (or the standalone script with `@MainOnly=1`); for normalized storage apply both contexts in order. The standalone consolidated script checks graph validity directly, including rollback rehearsal, without deferred EXECUTE checks. DBA should verify that `SELECT name FROM sys.procedures WHERE is_ms_shipped=0` returns no application-owned procedures and the new API passes readiness. No automatic DDL on startup.
- Enable normalized mode only after the approved offline cutover. Startup refuses normalized mode with automatic migration enabled or incomplete readiness. Legacy sources are intentionally frozen until exact-parity retirement. Run cleanup preflight, inspect dependencies including external consumers and obtain DBA/business approval before retirement. Use the separate DBA retirement SQL only after successful cutover and before traffic resumes. A successful preflight alone is not authorization to drop anything. Do not remove migration snapshots, compatibility contexts or SQL merely because the runtime does not directly reference them.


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
- GatewayConfigurationTests checks the checked-in UAT publish settings, shared API base paths (including the actual 3scale prefix), deployment URL/host guards, unchanged timeouts and synthetic bearer forwarding without live network.
- Manual testing stays for visual design, real Keycloak/3scale login and routes, session recycle, email and generated report content.

## Build, delivery and operations
```powershell
# Raw local publish only; use the UAT Visual Studio publish profile for IIS.
$publish = Join-Path $env:TEMP 'RelatedPartiesRegisterPortal-publish'
dotnet publish RelatedPartiesRegisterPortal/RelatedPartiesRegisterPortal.csproj -c Release -o $publish
docker build -f RelatedPartiesRegister/Dockerfile -t rbbh-api:local .
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath "$publish.zip" -Force
```
- The three supplied workflows are `build-and-push-artifact.yaml`, `codeql.yml` and `deploy-to-ocp.yaml`. The backend image build uses the repository root as its Docker context and `PROJECT_PATH=RelatedPartiesRegister`. The CodeQL build uses `SOLUTION_PATH=RelatedPartiesRegister.csproj` and `NUGET_CONFIG_PATH=nuget.config`. The frontend is **not** deployed by these workflows: publish it for IIS, package the published contents as a zip, and install with approved IIS configuration and HTTPS bindings.
- Configure GitHub environment variables `PROJECT_PATH=RelatedPartiesRegister`, `SOLUTION_PATH=RelatedPartiesRegister.csproj`, `NUGET_CONFIG_PATH=nuget.config`, `IMAGE_NAME`, `ARTIFACTORY_REGISTRY`, `ARTIFACTORY_REPOSITORY`, `ARTIFACTORY_USERNAME`, `OCP_SERVER`, `OCP_PROJECT_NAME` and `DOTNET_VERSION`. Configure `ARTIFACTORY_TOKEN` and `OCP_TOKEN` as secrets. The supplied deploy workflow sets the backend Application__PublicUrl to the confirmed UAT or PROD portal URL for notification links; it does not provision other API settings or secrets. Provision those and the trusted CA before rollout. Do not treat a successful image build as proof of a working API.
- Backend health: `/health/live` (process only) and `/health/ready` (SQL connectivity and schema/migration readiness, 503 on failure). Portal health is process-level without gateway readiness checks. Probe hosts must be in `AllowedHosts`. After a rollout also verify TLS and redirects, sign-in and permissions, deep links, notifications and the database state; an HTTP 200 alone is not enough.
- **CodeQL log safety:** operation logs use known HTTP method constants, route templates (not concrete request paths), classified error metadata and no mail recipient/subject/body or legal entity name. Raw correlation headers are not logged: only canonical GUID/W3C-style trace IDs are emitted, while the existing validated correlation header transport remains unchanged. Other identifiers are omitted from operational logs. The CodeQL workflow scans pushes on main, development and release-* as well as PRs and manual runs. Alerts shown for an old branch/commit must be verified by a successful fresh analysis of that branch; do not dismiss findings solely because the same code is fixed on development.
- Logs are structured with correlation IDs. `/metrics` must be reachable only through an approved network or auth policy. Alerting should cover error rate, database or Keycloak unavailability, failed migrations and report-generation failures.
- The API exposes `/metrics` independently of a scrape configuration. Configure any approved Prometheus scraper externally with the required authorization; the obsolete local `prometheus.yml` was not wired into deployment.
- Routine maintenance: security updates, controlled migrations, database backup, audit-log review, secret rotation, periodic role and permission review.

The supplied build workflow publishes a backend image on `release*` pushes or manual dispatch. The frontend IIS publish and test commands above must be run separately; the supplied workflows do not run the test suites.

## Localization and versioned Release Notes

Manage enabled languages in **LANGUAGES** and edit translations in
**LANGUAGE_PACKS**. An enabled language with a supported two- or three-letter
culture code appears in the application's language selector without adding a
frontend JSON file. Missing entries fall back to the configured database default language and then remain resource keys. The last successfully loaded pack for the same language can be retained on refresh failure. Static frontend fallback translations are disabled.

Apply the approved localization migration sequence, including `20261215190000_CompleteDatabaseLanguagePacks`, to seed frontend and backend display resources in BS, EN and DE. Existing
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
application baseline. The release list reads only persisted deployment history; it never calls the old public repository.
Apply migration `20261128170000_TrackReleaseNotes` before enabling ingestion.
The build workflow generates `deployment-release.json` using the actual checked-out repository and exact image commit. On OCP startup, `Development`/ `UAT` maps to UAT and `Production` to PROD. The worker registers the metadata once per environment/version, preserving comments and notification idempotency. Semver images use `vX.Y.Z+<12-character commit>` so reused tags preserve each revision. Untagged images use the full commit SHA. Metadata is packaged into the image: no OCP GitHub access, PAT, new OCP variable, or SQL change is required if the tracking migration is already applied. Older deployments are not fabricated. The first baseline includes history since the previous reachable semantic-version tag (or full reachable history if none). Remove any stale legacy `ReleaseNotes__DeploymentPayload` override to use the image metadata.

For IIS sign-out, Keycloak must allow the exact portal callback URL `https://rpregister.cbswebuat.mbdom.rbbh/signout-callback-oidc` (UAT) or `https://rpregister.mbdom.rbbh/signout-callback-oidc` (PROD). ID token hints are request-local and excluded from protected OIDC state. Keep IIS request filtering enabled. A fresh Kerberos/SPNEGO login may happen automatically after logout returns to the protected portal.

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
| BLOCKER | A Keycloak client secret was committed in an earlier version of `RelatedPartiesRegisterPortal/appsettings.json`. Tracked client-secret values are blank, but the old value remains in Git history. The authorized owner must rotate it in Keycloak and confirm that distributed copies are purged. History rewrite and rotation need explicit approval. |
| HIGH | UAT folder publish profile has the supplied gateway and prior UAT realm/client; confirm effective Keycloak client, current rotated secret and callback configuration. Both IIS hostnames are known; PROD profile exists; gateway/identity settings and deployment qualification are pending. |
| HIGH | SingleWorker mode is implemented for the confirmed one-worker IIS topology. Verify persistent protected key ring, automatic SSO after restart, and no parallel workers before release. A move to multiple workers requires a separate shared provider and coordination design. |
| HIGH | Frontend IIS uses standard RBI.Hosting defaults; replica, resource and rollout values need owner approval. Real SQL, Keycloak token claims and redirects, mail and CA chains are untested against production. |
| HIGH | UAT runs as Development in the supplied workflow; explicitly verify JWT client/audience validation mode, TLS/gateway routing and disabled automatic migrations. Release metadata also needs a consistent UAT runtime mapping. |
| HIGH | Normalized registry requires approved DBA cutover, both migration histories and readiness verification before activation. |
| MEDIUM | Backend exports are held in memory (imports limited to 10 MB / 5,000 rows); measure DataHub/search, reports and export payloads through the actual gateway. |
| MEDIUM | Portal health endpoints do not establish gateway or identity availability; real IIS smoke tests remain necessary. |

## Requirements and coverage
Original binary specifications are retained in `requirements/`; the older PDF is superseded. For current code-level contracts use the API controllers, frontend clients and tests as the source of truth. Changes normally begin on `development`; validate the backend and frontend solutions and test the six browser roles before promotion. The supplied workflows do not generate release notes or run browser tests.

### UAT DB upgrade and clean PROD release

See [DBA release package and ordered SQL checklist](RelatedPartiesRegister/DBScripts/deployment/README.md).
The latest AD identity change needs no bulk SQL user update; retain the existing
internal subject-binding marker. The procedure-free migration and registry
normalization are separate DB release steps. After exact parity and dependency
approval, the old physical/family source tables can be retired before traffic
resumes; the updated readiness check accepts either both frozen sources or both
retired sources. The legal identity table and compatibility adapters remain.
For clean PROD generate SQL from the final release checkout, not the old schema
dump; rehearse on a disposable database and obtain DBA/business sign-off.
