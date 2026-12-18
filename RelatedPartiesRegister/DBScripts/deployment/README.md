# Database release — UAT and clean PROD (v2.0.0)

## Important decisions

The current normalized physical registry has three principal tables: INDIVIDUALS, RELATED_PARTY_LINKS (PHYSICAL, FAMILY and LEGAL) and REGISTRY_MIGRATION_MAP. The historical physical RELATED_PERSONS and FAMILY_MEMBERS tables are migration sources only and can be retired with the included exact-parity gate. LEGAL_ENTITIES remains an identity table and LIMITS still references it. Its legacy relationship columns are retained because the legal compatibility write trigger still inserts into them; removing those columns requires a separate schema/application change. The compatibility views, triggers, mapping table and source ID sequences are **runtime objects**, not unused tables. Do not delete them.

The latest AD/HIID identity change needs **no mass UPDATE of LOGIN_CONFIRMED** and no column removal: the column is now the internal immutable subject-binding marker, not an email-verification gate. New accounts start at 0 and bind on authenticated SSO using centrally managed preferred_username. Do not bulk mark imported users confirmed. The procedure-free migrations are included in the deployment.

## 1. UAT — preserve the existing database

1. Select the UAT SQL instance and RelatedPartiesRegDB. Verify the server independently (same database name may exist on PROD).
2. DBA/authorized operator runs [inspection](../changes/20261216-registry-cleanup-preflight.sql), sends migration IDs, object states and counts only. If already fully retired, skip historical cutover and run postflight.
3. Stop backend (all replicas), workers and other writers. Take a verified restorable backup. Rehearse on a restored copy. Check downstream SQL/BI/job consumers of legacy tables.
4. If main history is complete through 20261211180000_SeedReportCoverage, use [consolidated cutover](../changes/20261215-registry-complete-cutover.sql) directly. Set @WritersStopped=1, leave @MainOnly=0 and @Apply=0 for rollback rehearsal; inspect results, then explicitly set @Apply=1 and execute whole file. If older history is missing, generate and review UAT-01-main-pending.sql first; it applies only pending EF migrations. Do not run on divergent migration histories without DBA reconciliation; do not run both alternate SQL and EF update workflows for the same registry migrations.
5. Check initial counts, graph, data parity and constraints; before restoring traffic run [retire legacy tables](02-retire-legacy-registry.sql). Set backup/writers and dependency approval flags to 1, rehearse @Apply=0, then @Apply=1 **only if PASS**. It refuses partial retirement, external FK/dependency references and any difference in projected legacy data. If live normalized writes already changed records, do not bypass this gate; DBA/business must reconcile historic rows and archive separately. No direct deletion on UAT without this gate. A failed retirement leaves frozen tables; normal operation can continue with normalized mode, pending approved cleanup.
6. On OCP set Database__ApplyMigrations=false and Database__UseNormalizedRegistry=true. Deploy the **updated** backend; earlier health checks required both frozen legacy tables. Never resume legacy-mode traffic after cutover. Ensure runtime account has approved access to new tables/views/sequences (not broad EXECUTE, DDL or db_owner). Restart/redeploy backend, then restart portal worker if needed. Re-test SSO, guest/new user, admin role assignment and refresh, role requests, notices, physical/family/legal CRUD, hierarchy, FBA ID, report/import/export, audit and permissions. Check readiness and logs.
7. Run [postflight](99-postflight.sql) once retired. Inspect DBCC output for any rows; rows mean constraint violations. Do not rerun historical consolidated cutover on the retired schema. Future main context migrations must explicitly account for retired tables.
8. Keep backup, change ticket and results. If anything fails before cutover completion, keep writers stopped; restore/reconcile under DBA supervision. Do not roll old application binaries back against normalized storage.

## 2. PROD — clean install for the DBA team

Generate the reviewed environment-independent SQL from the exact release checkout (on a development/build computer, **not** the database server). Prerequisites: Python 3.10+, .NET 10 SDK, EF CLI 10.0.3, NuGet access. From repository root:
    
    cd RelatedPartiesRegister
    dotnet tool restore
    cd ..
    python RelatedPartiesRegister/DBScripts/deployment/build-release-sql.py ./database-release-v2.0.0

The checked-in tool manifest pins EF CLI 10.0.3. Generator uses fake design-time SQL connection details; it never runs database update. The historic rprdb.sql is **not** the clean-install source: it is a schema-only dump with server-specific file paths and no seed rows or migration data.

The optional manual GitHub Actions workflow **Database release SQL (offline generation)** can produce a downloadable SQL artifact with the exact commit ID and checksums. The public runner could not reach the configured RBI NuGet proxy; run the generator on an approved network-connected workstation, or use an approved internal runner. Do not bypass the configured package source. The workflow is manual to avoid blocking deployment/normal pushes. It never deploys or connects to a database. Send the generated SQL package, this README and exact release commit to DBA. Run the full sequence first on a disposable SQL Server of the same version/collation. Do not sign off PROD if any step fails. Use SSMS SQLCMD Mode for the generated main scripts (or sqlcmd -b); stop on errors. Other scripts execute as single batches in normal SSMS. Do not continue after a failed step.

| Order | SQL | Purpose |
|---|---|---|
| 0 | PROD-00-reset-empty-database.sql | Optional for a genuinely table-free DB; otherwise resets existing empty schema while keeping the database, DB users and roles. Verify exact server and backup; rehearse then commit. If only approved reference/catalog rows exist, DBA may explicitly allow resetting those after validating exports. Refuses nonempty business tables. |
| 1 | PROD-01-main-clean.sql | Main EF migrations from zero to release state, including constraints, indexes, sequences, application data migrations, localization codebooks, views/triggers and no application-owned stored procedures in final schema. |
| 2 | PROD-02-role-catalog.sql | Populate missing technical role/permission catalog from source constants and role matrix; only for fresh environment, never apply to UAT. |
| 3 | PROD-03-normalized-cutover.sql | Full normalized schema, three compatibility views/write triggers, graph validation and registry migration history; rehearse and commit as for UAT. |
| 4 | PROD-04-first-admin.sql | Provision one explicitly approved AD user and administrator assignment, without credentials. Fill parameters securely; rehearse then commit. Required before administering from the UI. |
| 5 | PROD-05-retire-legacy.sql | Exact parity, dependency checks and removal of old physical/family tables. Rehearse and commit. No business data should exist. |
| 6 | 99-postflight.sql | Check final metadata, roles, reference catalogs, migrations and constraints. |
| 7 | Approved reference data and grants | Validate complete business-maintained codebooks against business owner's approved export; import any missing definitions/values separately using approved tooling. Reapply object-level grants lost by dropping tables, and grant normalized runtime DML and sequence use. Never copy UAT user records, notifications, limits or transactions. |

The migrations seed application-owned catalog resources and known codebook values, but do not necessarily contain every business-maintained codebook or custom role/assignment in UAT. No invented master data: business owner must approve the reference data and roles as part of PROD sign-off. Do not run DevelopmentDataSeeder on PROD: it inserts demo business records. No real initial admin identifiers are committed. No new app-owned stored procedures, permissions to execute such procedures, or automatic schema changes at startup.

## 3. Acceptance checklist

- [ ] UAT SQL inspection reviewed and restorable backup available.
- [ ] Procedure-free main migrations and normalized cutover rehearsed and applied.
- [ ] Legacy cleanup passed exact parity, or recorded as deferred with reason.
- [ ] OCP normalized registry flag true; automatic migrations false; new image deployed.
- [ ] Keycloak Service Accounts disabled if no other client integration relies on them; old AdminClient settings removed; standard authorization-code SSO, bearer validation and role authorization retained.
- [ ] IIS portal login/guest/assigned roles/request-role/refresh and core business flows pass.
- [ ] PROD SQL package generated from final release commit, independently tested from empty database and approved by DBA; complete reference catalog and first admin approved.
- [ ] No application-owned procedures; least-privilege runtime grants verified, no DDL.
- [ ] Database acceptance results attached to change/release ticket.

## Validation limits

These new DBA SQL helpers and the generator were reviewed statically; executing against SQL Server and generating the full EF SQL requires .NET/EF CLI and a test SQL instance. Do not treat unexecuted scripts as production-certified. Historical migration replay from an empty database must pass independently before the real release. 

### UAT audit localization hotfix (18 December 2026)

For a deployment without the registry schema cutover, run only [20261218-seed-audit-localization.sql](../changes/20261218-seed-audit-localization.sql) on the UAT database. It adds missing BS/EN/DE audit text, preserves existing translations and refreshes the language-pack version. The full release migrations also include the same idempotent seed, so the standalone script is not needed when applying the EF migration. No database schema change is required for the sidebar, open-ended physical relationships or role approval fixes.

### Optional final UAT test-data cleanup (after normalized retirement)

Use [UAT-05-clear-test-data.sql](UAT-05-clear-test-data.sql) ONLY after successful retirement and postflight, never on PROD. Obtain approval to delete test data (including audit logs), stop all writers, verify a restorable backup and the actual UAT SQL server via the DBA. In SSMS, run `SELECT CONVERT(sysname,SERVERPROPERTY('ServerName')), DB_NAME();`. Fill @ExpectedServer with the independently confirmed UAT server, set @BackupAndWritersVerified=1 and leave @Apply=0. Execute the whole batch; review the before/after counts and PASS with COMMITTED=0. Re-run with @Apply=1 only if approved. The script empties requested-role rows, role requests, reports, limits, capital, normalized physical/family/legal records and mapping rows, and audit logs. It retains all other table rows, including APP_USERS, USER_ROLES, ROLES, PERMISSIONS, ROLE_PERMISSIONS, codebooks, releases, period settings and existing notifications/delivery state. Existing notices can refer to removed test records; inspect pending deliveries with the business owner before resuming workers. It never resets sequences or disables constraints. Unexpected dependencies, triggers, nonempty target tables or changes to preserved row counts abort the transaction. Counts are not a full content checksum. Run on a restored UAT copy before executing live. Run 99-postflight again before resuming traffic, and verify permissions/empty lists from the portal. New operations can create fresh audit records afterwards.
