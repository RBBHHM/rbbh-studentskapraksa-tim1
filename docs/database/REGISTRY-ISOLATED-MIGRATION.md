# Isolated additive migration (not an application cutover)

The rehearsed payload is embedded in the backend and exposed as an EF migration
for RegistryMigrationContext only. The main ConnectedPartiesDbContext and its
snapshot are unchanged. The migration has its own dbo.__RegistryMigrationHistory
and cannot be rolled back via destructive EF Down. Never run this on an active
registry: the old services still write legacy tables. The context is not registered
in application DI. The explicit design-time connection variable is
REGISTRY_MIGRATION_CONNECTION_STRING. This migration is not approved for production
deployment until the service cutover and regression suite are complete.

The SQL Server regression test uses a GUID-named disposable database and checks
nested families, inactive historical duplicates, legal link mapping, stable IDs,
and actual sequence allocation. The model snapshot test checks for pending
changes independently of SQL connectivity. Both must pass before cutover.

The application still uses legacy storage; import/export, reports, HR, frontend
and all other legacy write/read paths have not been switched. No cleanup of legacy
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
