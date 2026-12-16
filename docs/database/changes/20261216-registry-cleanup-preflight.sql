/*
    Read-only inspection for the next registry rollout and eventual legacy cleanup.
    Run the entire batch in SSMS on RelatedPartiesRegDB, before or after cutover.
    No DDL, DML, permission changes, graph execution or data values are returned.
    Visibility depends on the caller's permissions; empty dependency results
    never prove absence of external consumers. A PASS here is not a release approval.
*/
SET NOCOUNT ON;
DECLARE @ExpectedDatabase sysname = N'RelatedPartiesRegDB';
IF DB_NAME() <> @ExpectedDatabase THROW 51250, 'Unexpected database.', 1;
IF @@TRANCOUNT <> 0 THROW 51251, 'Run outside an existing transaction.', 1;

SELECT DB_NAME() AS DATABASE_NAME,
    HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'VIEW DEFINITION') AS DATABASE_VIEW_DEFINITION,
    CASE WHEN OBJECT_ID(N'dbo.ValidateRegistryGraph', N'P') IS NOT NULL
        THEN HAS_PERMS_BY_NAME(N'dbo.ValidateRegistryGraph', N'OBJECT', N'EXECUTE')
        ELSE NULL END AS GRAPH_EXECUTE_PERMISSION_IF_PRESENT,
    HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'EXECUTE') AS SCHEMA_EXECUTE_PERMISSION;

SELECT wanted.OBJECT_NAME, wanted.EXPECTED_TYPE,
    CASE WHEN found.object_id IS NULL THEN N'NOT_VISIBLE_OR_ABSENT' ELSE N'PRESENT' END AS OBJECT_STATE,
    CASE WHEN found.type = N'TR' THEN CONVERT(int, tr.is_disabled) END AS TRIGGER_DISABLED
FROM (VALUES
    (N'RELATED_PERSONS', N'U'), (N'FAMILY_MEMBERS', N'U'), (N'LEGAL_ENTITIES', N'U'),
    (N'INDIVIDUALS', N'U'), (N'RELATED_PARTY_LINKS', N'U'), (N'REGISTRY_MIGRATION_MAP', N'U'),
    (N'__EFMigrationsHistory', N'U'), (N'__RegistryMigrationHistory', N'U'),
    (N'REGISTRY_PHYSICAL_COMPAT', N'V'), (N'REGISTRY_FAMILY_COMPAT', N'V'), (N'REGISTRY_LEGAL_COMPAT', N'V'),
    (N'ValidateRegistryGraph', N'P'), (N'IndividualsIdSequence', N'SO'), (N'RelatedPartyLinksIdSequence', N'SO'),
    (N'TR_REGISTRY_PHYSICAL_COMPAT_WRITE', N'TR'), (N'TR_REGISTRY_FAMILY_COMPAT_WRITE', N'TR'),
    (N'TR_REGISTRY_LEGAL_COMPAT_WRITE', N'TR'), (N'TR_RELATED_PERSONS_REGISTRY_FREEZE', N'TR'),
    (N'TR_FAMILY_MEMBERS_REGISTRY_FREEZE', N'TR'), (N'TR_LEGAL_ENTITIES_REGISTRY_FREEZE', N'TR')
) wanted(OBJECT_NAME, EXPECTED_TYPE)
OUTER APPLY (SELECT o.object_id, o.type FROM sys.objects o
    WHERE o.schema_id = SCHEMA_ID(N'dbo') AND o.name = wanted.OBJECT_NAME
        AND o.type = wanted.EXPECTED_TYPE) found
LEFT JOIN sys.triggers tr ON tr.object_id = found.object_id
ORDER BY wanted.EXPECTED_TYPE, wanted.OBJECT_NAME;

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT TOP (10) MigrationId AS RECENT_MAIN_MIGRATION
        FROM dbo.__EFMigrationsHistory ORDER BY MigrationId DESC;';
IF OBJECT_ID(N'dbo.__RegistryMigrationHistory', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT MigrationId AS REGISTRY_MIGRATION
        FROM dbo.__RegistryMigrationHistory ORDER BY MigrationId;';

-- Counts are diagnostic only. Legacy sources stop changing after cutover,
-- so their counts need not match current normalized rows after new writes.
IF OBJECT_ID(N'dbo.RELATED_PERSONS', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT COUNT_BIG(*) AS LEGACY_PHYSICAL_ROWS FROM dbo.RELATED_PERSONS;';
IF OBJECT_ID(N'dbo.FAMILY_MEMBERS', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT COUNT_BIG(*) AS LEGACY_FAMILY_ROWS FROM dbo.FAMILY_MEMBERS;';
IF OBJECT_ID(N'dbo.LEGAL_ENTITIES', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT COUNT_BIG(*) AS LEGAL_IDENTITY_ROWS FROM dbo.LEGAL_ENTITIES;';
IF OBJECT_ID(N'dbo.RELATED_PARTY_LINKS', N'U') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT LINK_KIND, COUNT_BIG(*) AS CURRENT_LINKS
        FROM dbo.RELATED_PARTY_LINKS GROUP BY LINK_KIND ORDER BY LINK_KIND;';

-- All FKs touching the two retirement candidates (internal and external).
SELECT fk.name AS FOREIGN_KEY_NAME,
    OBJECT_SCHEMA_NAME(fk.parent_object_id) AS REFERENCING_SCHEMA,
    OBJECT_NAME(fk.parent_object_id) AS REFERENCING_TABLE,
    OBJECT_SCHEMA_NAME(fk.referenced_object_id) AS REFERENCED_SCHEMA,
    OBJECT_NAME(fk.referenced_object_id) AS REFERENCED_TABLE,
    fk.is_disabled, fk.is_not_trusted, fk.delete_referential_action_desc
FROM sys.foreign_keys fk
WHERE fk.parent_object_id IN (OBJECT_ID(N'dbo.RELATED_PERSONS', N'U'), OBJECT_ID(N'dbo.FAMILY_MEMBERS', N'U'))
   OR fk.referenced_object_id IN (OBJECT_ID(N'dbo.RELATED_PERSONS', N'U'), OBJECT_ID(N'dbo.FAMILY_MEMBERS', N'U'))
ORDER BY fk.name;

-- Resolved and unresolved SQL expression references. Does not detect every
-- dynamic SQL, external application, synonym chain or cross-database job.
SELECT DISTINCT OBJECT_SCHEMA_NAME(d.referencing_id) AS REFERENCING_SCHEMA,
    OBJECT_NAME(d.referencing_id) AS REFERENCING_OBJECT,
    d.referenced_database_name, d.referenced_schema_name, d.referenced_entity_name,
    d.is_schema_bound_reference
FROM sys.sql_expression_dependencies d
WHERE d.referenced_id IN (OBJECT_ID(N'dbo.RELATED_PERSONS', N'U'), OBJECT_ID(N'dbo.FAMILY_MEMBERS', N'U'))
   OR UPPER(d.referenced_entity_name) IN (N'RELATED_PERSONS', N'FAMILY_MEMBERS')
ORDER BY REFERENCING_SCHEMA, REFERENCING_OBJECT, d.referenced_entity_name;

-- Review potential legacy legal relationship/audit columns. The identity
-- table itself must remain; LIMITS retains its legal-entity FK.
SELECT col.name AS LEGAL_COLUMN, TYPE_NAME(col.user_type_id) AS COLUMN_TYPE,
    col.max_length, col.is_nullable, dc.name AS DEFAULT_CONSTRAINT
FROM sys.columns col
LEFT JOIN sys.default_constraints dc ON dc.object_id = col.default_object_id
WHERE col.object_id = OBJECT_ID(N'dbo.LEGAL_ENTITIES', N'U')
  AND col.name IN (N'BASIS_OF_CONNECTION', N'CONNECTED_WITH_BANK', N'DATE_FROM', N'DATE_TO',
    N'STATUS', N'VERIFIED_BY', N'VERIFIED_AT', N'IS_ACTIVE', N'CREATED_AT', N'CREATED_BY', N'MODIFIED_AT', N'MODIFIED_BY')
ORDER BY col.column_id;

SELECT N'INSPECTION_ONLY' AS RESULT,
    N'Do not drop old tables or columns. Current application readiness requires the freeze triggers. Complete rehearsal, normalized UAT and separate cleanup release first.' AS NEXT_STEP;
