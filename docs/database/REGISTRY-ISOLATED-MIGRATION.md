# Isolated additive migration (not an application cutover)

The rehearsed payload is embedded in the backend and exposed as an EF migration
for RegistryMigrationContext only. The main ConnectedPartiesDbContext and its
snapshot are unchanged. The migration has its own dbo.__RegistryMigrationHistory
and cannot be rolled back via destructive EF Down. Never run this on an active
registry: the old services still write legacy tables. The migration context is not used to apply migrations at application startup. The explicit design-time connection variable is
REGISTRY_MIGRATION_CONNECTION_STRING. This migration is not approved for production
deployment until the service cutover and regression suite are complete.

The SQL Server regression test uses a GUID-named disposable database and checks
nested families, inactive historical duplicates, legal link mapping, stable IDs,
and actual sequence allocation. The model snapshot test checks for pending
changes independently of SQL connectivity. Both must pass before cutover.

The default application configuration still uses legacy storage; the optional compatibility mode routes existing registry entities to normalized views. Full import/export, reports, HR and browser parity must still be verified before deployment. No cleanup of legacy
tables, data, codebooks or columns is included. Do not treat this commit as final
approval or as evidence that the new EF migration has been executed.

## Compatibility storage migration

The second isolated migration creates three writable compatibility views and freezes
legacy source writes. This is an explicit cutover candidate, not an automatic
deployment. The existing services can be exercised using
RegistryCompatibilityDbContext against the migrated disposable database. Existing
API IDs are resolved via the durable map. SQL write triggers route changes to the
identity and relationship tables in the same transaction as existing application
audit writes. Legal identity stays in LEGAL_ENTITIES; its required old relationship
columns remain until a separate verified cleanup. The view and link, not those old
columns, are the authoritative relationship data after switching.

The DI registration now supports explicit Database__UseNormalizedRegistry=true, default false. Startup refuses normalized mode without complete migration history and compatibility objects. Do not apply the second migration
to a database still receiving traffic from the legacy application. Final cleanup
and activation require successful SQL CRUD, report and API/browser regression
results.

The CI SQL Server collation is explicitly Latin1_General_100_CI_AS to match the existing localization migration comparison assumptions; this does not alter existing codebooks or production database collation. Verify other target collations separately.

## Write optimization and readiness (third isolated migration)

The new migration only alters the three compatibility write triggers. Physical and family relationship validation still runs on inserts, deletes, parent/root changes, active-state changes and physical special-relation changes. Identity and audit-only edits no longer invoke the recursive whole-graph procedure. Legal links cannot participate in that hierarchy and skip it. Existing transaction locks, FK constraints, source-ID mapping and freeze triggers remain in force. No new index, timeout, or financial calculation change is introduced.

Readiness requires all three tables, both sequences, compatibility views, graph procedure, complete migration history and six enabled triggers. The expanded disposable SQL test exercises CRUD, cycle rejection, legal limit dependencies, rollback and freeze behavior. This is test coverage, not a statement that migration or tests have passed in UAT.

## Remaining rollout gates

1. On a restored SQL Server copy, apply the current main migrations first, stop all legacy writers, run all three isolated registry migrations with the explicitly approved connection, and reconcile fields and relationship IDs.
2. Enable normalized configuration only after migrations succeed. Run SQL, API and browser regression, including FBA, daily/monthly reports, limits, import/export, permissions and HR.
3. Compare actual execution plans, logical reads and elapsed time for representative small and large queries and writes against the same data (including unassigned financial balances). No measured production speedup can be claimed until then.
4. Establish and test rollback/restore-replay before scheduling production cutover. Do not drop old tables or columns; do not merely switch the flag back after normalized writes.

Physical workbook imports now limit SQL result rows to candidate identity/parent identifiers for standard alphanumeric input; the existing ordinal duplicate and parent resolution remain authoritative. Unusual legacy values are retained for exact checks, and Unicode/punctuation input or non-SQL providers retain the original lookup. No import rule is changed.

## Single-file DBA release

Use [20261215-registry-complete-cutover.sql](changes/20261215-registry-complete-cutover.sql) for the coordinated release from the main EF baseline through 20261211180000_SeedReportCoverage. It includes 15 recent main-context migrations (including both language-pack seeds) and all three registry migrations. The default is rollback rehearsal; set the explicit database name, confirm writers are stopped and a restorable backup exists, then execute the entire file. Only set `@Apply=1` after review and successful rehearsal. The script writes both EF migration histories in the same transaction, rejects missing baseline or unexpected newer migrations, and does not drop legacy storage. The SQL Server integration test covers rollback, commit, re-execution, EF migration history and normalized readiness. Do not apply parallel EF migrations while running this file.

### Deferred EXECUTE permission

If the deployment principal cannot execute dbo.ValidateRegistryGraph, the single-file SQL release supports two explicit modes. Set `@MainOnly=1` (with `@AllowDeferredGraphCheck=0`) to rehearse or apply main-context migrations without creating normalized storage or freezing legacy sources. Keep Database__UseNormalizedRegistry=false. For a full rollback-only rehearsal, `@Apply=0, @MainOnly=0, @AllowDeferredGraphCheck=1` reports PENDING_EXECUTE_PERMISSION if the procedure cannot be executed; all changes roll back. This is not a passed graph validation or approval to cut over. After the authorized principal has EXECUTE on the procedure, repeat with `@AllowDeferredGraphCheck=0` and require PASS for both structure and graph checks before approving a full commit. The script refuses to commit while deferred graph checking is enabled and does not grant any permissions.


### Test environment checkpoint — 2026-12-15

The operator's SSMS output showed a successful main-only commit
(`COMMITTED=1`, `MAIN_MIGRATION_CHECK=PASS`, `REGISTRY_CUTOVER=NOT_STARTED`).
This is evidence for the main-context release only, not for normalized
registry storage or performance. Keep `Database__UseNormalizedRegistry=false`.
Do not reapply or manually edit EF history to bypass release checks.

When the DBA grants the necessary procedure execution permission:

1. Confirm the correct database, stop writers and verify a restorable backup.
2. Run the complete cutover SQL file with `@Apply=0`, `@MainOnly=0`,
   `@AllowDeferredGraphCheck=0` and `@WritersStopped=1`. Require the successful
   full rollback rehearsal, including graph validation, not a deferred check.
3. Only after the rehearsal, CI regression and release approval, repeat with
   `@Apply=1` and all other flags unchanged. Verify the committed registry
   history and readiness; enable normalized mode only on the matching application release.
4. Before resuming traffic, verify CRUD, family connections, roles, audit,
   language packs, imports/exports and the daily/monthly/FBA totals against
   the baseline, and verify backup/restore. Record execution plans, logical
   reads and timings separately; no performance figures are assumed.

The 2026-12-15 development review also identified a historical secret-scanning
failure. Follow the organization's security process for assessing exposure,
rotating/revoking affected credentials and remediating history as approved.
Do not suppress the scanner to publish images. CI completion and UAT parity
are separate release gates.


### 2026-12-16 status and retirement gate

Development commit eea2cf3 (CI run 49745885408) passed all 410 backend unit,
296 Blazor unit and 522 SQL/HTTP integration tests, including normalized
registry migration/release tests. Browser and historical secret scan still
failed; image publishing was skipped. This is not a deployment approval.

Use [20261216-registry-cleanup-preflight.sql](changes/20261216-registry-cleanup-preflight.sql)
for read-only inventory now and again after normalized UAT. A NULL execution
permission for a procedure not yet created is expected and not a permission
approval. Ask the DBA to perform the full rehearsal/commit with an authorized
principal (or arrange an approved temporary permission covering procedure
creation and execution). Do not grant broad permissions from the script.

**Do not drop FAMILY_MEMBERS or RELATED_PERSONS yet.** The normalized mode
uses those source names only as stable map discriminators and uses views for
registry reads/writes; the current health check and consolidated deployment
script nevertheless require their freeze triggers. Physical removal would
break both. LEGAL_ENTITIES stays as the legal identity table with the stable
ID referenced by LIMITS; the current legal write trigger also still populates
required legacy columns on INSERT.

The separately approved retirement release must update health and deployment
checks, remove dependencies on the frozen tables, alter the legal compatibility
write trigger before retiring redundant legal relationship columns, reconcile EF
models and migrations, preserve identifiers and historical audit/report data,
and test the entire upgrade and restore/replay path on a restored copy. Do not
remove family links, historic mapping tags or compatibility views simply because
no legacy FAMILY_MEMBERS rows exist in the observed test database. No physical
cleanup is included or authorized for execution by this preflight.
