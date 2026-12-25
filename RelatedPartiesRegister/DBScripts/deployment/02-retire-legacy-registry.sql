/*
 BOTH environments, after successful complete cutover, before resuming writers.
 Execute as a single batch. Rehearse @Apply=0, then explicitly approve @Apply=1.
 Requires exact parity at time of retirement; if normalized writes have occurred,
 stop and reconcile separately. No force option. Keep restorable pre-cutover backup.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedDatabase sysname=N'RelatedPartiesRegDB';
DECLARE @Apply bit=0, @BackupAndWritersVerified bit=0, @DependenciesApproved bit=0;
IF DB_NAME()<>@ExpectedDatabase OR @@TRANCOUNT<>0 THROW 51300,'Wrong database or existing transaction.',1;
IF @BackupAndWritersVerified<>1 OR @DependenciesApproved<>1
    THROW 51301,'Verify backup, stop all writers and approve internal/external dependencies first.',1;
IF HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION')<>1
    THROW 51302,'Full database metadata visibility required.',1;
BEGIN TRY
    BEGIN TRAN;
    DECLARE @lock int;
    EXEC @lock=sys.sp_getapplock @Resource=N'RegistryNormalizedMutation',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=0;
    IF @lock<0 THROW 51303,'Registry is busy.',1;
    EXEC @lock=sys.sp_getapplock @Resource=N'RegistryNormalizedDeployment',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=0;
    IF @lock<0 THROW 51303,'Deployment is busy.',1;

    IF OBJECT_ID(N'dbo.__RegistryMigrationHistory',N'U') IS NULL THROW 51304,'Registry migration history missing.',1;
    IF NOT EXISTS(SELECT 1 FROM dbo.__RegistryMigrationHistory WHERE MigrationId=N'20261217101000_RemoveRegistryGraphProcedure')
        THROW 51304,'Complete the procedure-free cutover first.',1;
    IF EXISTS(SELECT 1 FROM sys.procedures WHERE is_ms_shipped=0)
        THROW 51305,'Unexpected custom procedures remain.',1;
    IF (SELECT COUNT(*) FROM sys.triggers WHERE is_disabled=0 AND object_id IN (
        OBJECT_ID(N'dbo.TR_REGISTRY_PHYSICAL_COMPAT_WRITE',N'TR'),
        OBJECT_ID(N'dbo.TR_REGISTRY_FAMILY_COMPAT_WRITE',N'TR'),
        OBJECT_ID(N'dbo.TR_REGISTRY_LEGAL_COMPAT_WRITE',N'TR'),
        OBJECT_ID(N'dbo.TR_LEGAL_ENTITIES_REGISTRY_FREEZE',N'TR')))<>4
        OR OBJECT_ID(N'dbo.INDIVIDUALS',N'U') IS NULL
        OR OBJECT_ID(N'dbo.RELATED_PARTY_LINKS',N'U') IS NULL
        OR OBJECT_ID(N'dbo.REGISTRY_MIGRATION_MAP',N'U') IS NULL
        THROW 51306,'Normalized storage not ready.',1;

    DECLARE @physical int=OBJECT_ID(N'dbo.RELATED_PERSONS',N'U'), @family int=OBJECT_ID(N'dbo.FAMILY_MEMBERS',N'U');
    IF @physical IS NULL AND @family IS NULL
    BEGIN
        COMMIT;
        SELECT N'ALREADY_RETIRED' AS RESULT;
        RETURN;
    END;
    IF @physical IS NULL OR @family IS NULL THROW 51307,'Partial retirement: investigate.',1;
    IF (SELECT COUNT(*) FROM sys.triggers WHERE is_disabled=0 AND object_id IN (
        OBJECT_ID(N'dbo.TR_RELATED_PERSONS_REGISTRY_FREEZE',N'TR'),OBJECT_ID(N'dbo.TR_FAMILY_MEMBERS_REGISTRY_FREEZE',N'TR')))<>2
        THROW 51308,'Legacy sources are not frozen.',1;
    IF EXISTS(SELECT 1 FROM sys.foreign_keys
        WHERE referenced_object_id IN (@physical,@family) AND parent_object_id NOT IN (@physical,@family))
        THROW 51309,'External foreign keys reference legacy registry tables.',1;
    IF EXISTS(SELECT 1 FROM sys.sql_expression_dependencies d
        WHERE (d.referenced_id IN (@physical,@family) OR UPPER(d.referenced_entity_name) IN (N'RELATED_PERSONS',N'FAMILY_MEMBERS'))
        AND d.referencing_id NOT IN (@physical,@family)
        AND NOT EXISTS(SELECT 1 FROM sys.triggers t WHERE t.object_id=d.referencing_id AND t.parent_id IN (@physical,@family)))
        THROW 51310,'SQL objects still reference legacy registry tables.',1;

    -- Compare EVERY legacy column, including inactive and audit fields, both directions.
    DECLARE @table sysname, @view sysname, @columns nvarchar(max), @sql nvarchar(max);
    DECLARE parity CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM (VALUES
        (N'RELATED_PERSONS',N'REGISTRY_PHYSICAL_COMPAT'),
        (N'FAMILY_MEMBERS',N'REGISTRY_FAMILY_COMPAT')) AS x(t,v);
    OPEN parity;
    FETCH NEXT FROM parity INTO @table,@view;
    WHILE @@FETCH_STATUS=0
    BEGIN
        IF EXISTS(SELECT 1 FROM sys.columns c WHERE c.object_id=OBJECT_ID(N'dbo.'+@table)
            AND NOT EXISTS(SELECT 1 FROM sys.columns v WHERE v.object_id=OBJECT_ID(N'dbo.'+@view) AND v.name=c.name))
            THROW 51311,'A legacy column has no compatibility projection.',1;
        SELECT @columns=STRING_AGG(CONVERT(nvarchar(max),CASE WHEN c.system_type_id IN (167,175,231,239)
          THEN N'CONVERT(varbinary(max),'+QUOTENAME(c.name)+N')' ELSE QUOTENAME(c.name) END),N',')
          WITHIN GROUP(ORDER BY c.column_id) FROM sys.columns c WHERE c.object_id=OBJECT_ID(N'dbo.'+@table);
        SET @sql=N'IF EXISTS(SELECT '+@columns+N' FROM dbo.'+QUOTENAME(@table)+N' EXCEPT SELECT '+@columns+N' FROM dbo.'+QUOTENAME(@view)+N')
          OR EXISTS(SELECT '+@columns+N' FROM dbo.'+QUOTENAME(@view)+N' EXCEPT SELECT '+@columns+N' FROM dbo.'+QUOTENAME(@table)+N')
          THROW 51312,''Legacy/normalized data differs; reconcile before retirement.'',1;';
        EXEC sys.sp_executesql @sql;
        FETCH NEXT FROM parity INTO @table,@view;
    END;
    CLOSE parity; DEALLOCATE parity;
    DROP TABLE dbo.FAMILY_MEMBERS;
    DROP TABLE dbo.RELATED_PERSONS;
    IF @Apply=1 COMMIT ELSE ROLLBACK;
    SELECT @Apply AS COMMITTED,N'PASS' AS EXACT_PARITY,N'PASS' AS RETIREMENT_CHECK;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK;
    THROW;
END CATCH;
