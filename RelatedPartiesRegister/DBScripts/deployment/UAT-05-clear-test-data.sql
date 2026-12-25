/*
UAT ONLY — targeted test-data cleanup AFTER normalized registry retirement.
Run as one batch, on the independently verified UAT SQL instance.
No DROP, TRUNCATE, constraint disabling, identity reseeding or permission changes.
All non-target tables (including users, grants, codebooks, releases,
period settings and notices) are excluded; counts are checked before commit.
Stop all database writers and take a verified restorable backup first.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedServer sysname=N''; -- exact SERVERPROPERTY('ServerName') from independently verified UAT
DECLARE @BackupAndWritersVerified bit=0, @Apply bit=0;

IF DB_NAME()<>N'RelatedPartiesRegDB' OR @@TRANCOUNT<>0
    THROW 51600,'Unexpected database or existing transaction.',1;
IF @ExpectedServer=N'' OR @ExpectedServer<>CONVERT(sysname,SERVERPROPERTY('ServerName'))
    THROW 51601,'Enter the independently verified UAT server name.',1;
IF @BackupAndWritersVerified<>1
    THROW 51602,'Verify backup and stop all writers first.',1;
IF ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),0)<>1
    THROW 51603,'Full metadata visibility required.',1;
IF OBJECT_ID(N'dbo.RELATED_PERSONS',N'U') IS NOT NULL OR OBJECT_ID(N'dbo.FAMILY_MEMBERS',N'U') IS NOT NULL
    THROW 51604,'Complete legacy retirement before cleanup.',1;
IF OBJECT_ID(N'dbo.__RegistryMigrationHistory',N'U') IS NULL
    THROW 51605,'Normalized migration history missing.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.__RegistryMigrationHistory WHERE MigrationId=N'20261217101000_RemoveRegistryGraphProcedure')
    THROW 51605,'Complete normalized cutover first.',1;
IF (SELECT COUNT(*) FROM sys.triggers WHERE is_disabled=0 AND object_id IN
    (OBJECT_ID(N'dbo.TR_REGISTRY_PHYSICAL_COMPAT_WRITE',N'TR'),
     OBJECT_ID(N'dbo.TR_REGISTRY_FAMILY_COMPAT_WRITE',N'TR'),
     OBJECT_ID(N'dbo.TR_REGISTRY_LEGAL_COMPAT_WRITE',N'TR'),
     OBJECT_ID(N'dbo.TR_LEGAL_ENTITIES_REGISTRY_FREEZE',N'TR')))<>4
    THROW 51606,'Required registry triggers are not enabled.',1;

DECLARE @targets table (id int PRIMARY KEY, name sysname NOT NULL);
INSERT @targets SELECT t.object_id,t.name FROM sys.tables t
WHERE t.schema_id=SCHEMA_ID(N'dbo') AND t.name IN
(N'REQUESTED_ROLE',N'ROLE_REQUESTS',N'REPORTS',N'LIMITS',N'CAPITALS',
 N'LEGAL_ENTITIES',N'RELATED_PARTY_LINKS',N'INDIVIDUALS',N'REGISTRY_MIGRATION_MAP',N'AUDIT_LOGS');
IF (SELECT COUNT(*) FROM @targets)<>10
    THROW 51607,'Expected target table missing; review schema.',1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID(N'dbo') AND name IN
    (N'APP_USERS',N'USER_ROLES',N'ROLES',N'PERMISSIONS',N'ROLE_PERMISSIONS',
     N'CODELIST_DEFINITIONS',N'CODELIST_VALUES',N'TRACKED_RELEASES'))<>8
    THROW 51608,'Expected protected table missing.',1;

-- Refuse any external FK to a deletion target, including cascading actions.
IF EXISTS(SELECT 1 FROM sys.foreign_keys f JOIN @targets t ON t.id=f.referenced_object_id
    WHERE NOT EXISTS(SELECT 1 FROM @targets p WHERE p.id=f.parent_object_id))
    THROW 51609,'A retained table references a target; DBA review required.',1;
-- No unexpected triggers may alter preserved data during the cleanup.
IF EXISTS(SELECT 1 FROM sys.triggers tr JOIN @targets t ON t.id=tr.parent_id
    WHERE tr.is_disabled=0 AND tr.object_id<>OBJECT_ID(N'dbo.TR_LEGAL_ENTITIES_REGISTRY_FREEZE',N'TR'))
    THROW 51610,'Unexpected enabled target trigger; DBA review required.',1;
IF (SELECT COUNT(*) FROM sys.triggers WHERE parent_id=OBJECT_ID(N'dbo.REGISTRY_LEGAL_COMPAT',N'V') AND is_disabled=0)<>1
    THROW 51610,'Unexpected legal compatibility trigger configuration.',1;

DECLARE @inventory table(id int PRIMARY KEY, schema_name sysname, table_name sysname,
    target bit, before_rows bigint, after_rows bigint);
BEGIN TRY
    BEGIN TRAN;
    DECLARE @lock int;
    EXEC @lock=sys.sp_getapplock @Resource=N'RegistryNormalizedMutation',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=0;
    IF @lock<0 THROW 51611,'Registry is busy.',1;
    EXEC @lock=sys.sp_getapplock @Resource=N'RegistryNormalizedDeployment',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=0;
    IF @lock<0 THROW 51611,'Deployment is busy.',1;

    INSERT @inventory(id,schema_name,table_name,target)
    SELECT t.object_id,SCHEMA_NAME(t.schema_id),t.name,CASE WHEN d.id IS NULL THEN 0 ELSE 1 END
    FROM sys.tables t LEFT JOIN @targets d ON d.id=t.object_id WHERE t.is_ms_shipped=0;
    DECLARE @id int,@schema sysname,@table sysname,@rows bigint,@sql nvarchar(max);
    DECLARE counts CURSOR LOCAL FAST_FORWARD FOR SELECT id,schema_name,table_name FROM @inventory;
    OPEN counts;
    FETCH NEXT FROM counts INTO @id,@schema,@table;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @sql=N'SELECT @n=COUNT_BIG(*) FROM '+QUOTENAME(@schema)+N'.'+QUOTENAME(@table)+N';';
        EXEC sys.sp_executesql @sql,N'@n bigint OUTPUT',@n=@rows OUTPUT;
        UPDATE @inventory SET before_rows=@rows WHERE id=@id;
        FETCH NEXT FROM counts INTO @id,@schema,@table;
    END;
    CLOSE counts;

    -- Child rows first; use the legal write view rather than bypassing its freeze trigger.
    DELETE FROM dbo.REQUESTED_ROLE;
    DELETE FROM dbo.ROLE_REQUESTS;
    DELETE FROM dbo.REPORTS;
    DELETE FROM dbo.LIMITS;
    DELETE FROM dbo.CAPITALS;
    DELETE FROM dbo.REGISTRY_LEGAL_COMPAT;
    DELETE FROM dbo.RELATED_PARTY_LINKS;
    DELETE FROM dbo.INDIVIDUALS;
    DELETE FROM dbo.REGISTRY_MIGRATION_MAP;
    DELETE FROM dbo.AUDIT_LOGS;

    OPEN counts;
    FETCH NEXT FROM counts INTO @id,@schema,@table;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @sql=N'SELECT @n=COUNT_BIG(*) FROM '+QUOTENAME(@schema)+N'.'+QUOTENAME(@table)+N';';
        EXEC sys.sp_executesql @sql,N'@n bigint OUTPUT',@n=@rows OUTPUT;
        UPDATE @inventory SET after_rows=@rows WHERE id=@id;
        FETCH NEXT FROM counts INTO @id,@schema,@table;
    END;
    CLOSE counts; DEALLOCATE counts;
    IF EXISTS(SELECT 1 FROM @inventory WHERE (target=1 AND after_rows<>0) OR (target=0 AND after_rows<>before_rows))
        THROW 51612,'Target not empty or retained table count changed; rollback.',1;
    SELECT schema_name,table_name,CASE target WHEN 1 THEN N'EMPTY' ELSE N'PRESERVE' END AS action,
        before_rows,after_rows FROM @inventory ORDER BY target DESC,schema_name,table_name;
    IF @Apply=1 COMMIT ELSE ROLLBACK;
    SELECT @Apply AS COMMITTED,N'PASS' AS CLEANUP_CHECK;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK;
    THROW;
END CATCH;
