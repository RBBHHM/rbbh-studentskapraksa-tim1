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
