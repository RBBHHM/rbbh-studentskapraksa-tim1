/* PROD ONLY. DBA: existing dedicated, empty application database.
   This never drops the database, users, schemas or roles. Stops on any business rows.
   Set explicit server, review metadata and grants, take backup, stop writers.
   Run rehearsal before @Apply=1. Re-executing after go-live is prohibited. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedServer sysname=N'REPLACE_WITH_APPROVED_PROD_SERVER',
        @ExpectedDatabase sysname=N'RelatedPartiesRegDB';
DECLARE @Apply bit=0,@ApprovedEmptyDedicatedDatabase bit=0,@AllowReferenceRows bit=0;
IF @ExpectedServer<>CONVERT(sysname,SERVERPROPERTY('ServerName')) OR DB_NAME()<>@ExpectedDatabase OR @@TRANCOUNT<>0
    THROW 51400,'Wrong server/database or existing transaction.',1;
IF @ApprovedEmptyDedicatedDatabase<>1 OR HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION')<>1
    THROW 51401,'DBA approval, backup, stopped writers and metadata visibility required.',1;
IF EXISTS(SELECT 1 FROM sys.objects WHERE is_ms_shipped=0 AND type IN ('U','V','P','SO','FN','IF','TF','SN') AND schema_id<>SCHEMA_ID('dbo'))
    THROW 51402,'Non-dbo objects exist. Review manually.',1;
IF EXISTS(SELECT 1 FROM sys.objects WHERE is_ms_shipped=0 AND type IN ('FN','IF','TF','SN'))
    THROW 51402,'Unexpected functions or synonyms. Review manually.',1;
BEGIN TRY
    BEGIN TRAN;
    DECLARE @name sysname,@sql nvarchar(max),@rows bigint;
    DECLARE counts CURSOR LOCAL FAST_FORWARD FOR SELECT name FROM sys.tables WHERE is_ms_shipped=0 ORDER BY name;
    OPEN counts; FETCH NEXT FROM counts INTO @name;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @sql=N'SELECT @n=COUNT_BIG(*) FROM dbo.'+QUOTENAME(@name)+N' WITH (TABLOCKX,HOLDLOCK);';
        EXEC sys.sp_executesql @sql,N'@n bigint OUTPUT',@n=@rows OUTPUT;
        SELECT @name AS TABLE_NAME,@rows AS ROW_COUNT;
        IF @rows>0 AND NOT (@AllowReferenceRows=1 AND @name IN
            (N'__EFMigrationsHistory',N'__RegistryMigrationHistory',N'CODELIST_DEFINITIONS',N'CODELIST_VALUES',N'ROLES',N'PERMISSIONS',N'ROLE_PERMISSIONS'))
            THROW 51403,'Nonempty table: reset refused. Never reset a database containing business/user data.',1;
        FETCH NEXT FROM counts INTO @name;
    END;
    CLOSE counts; DEALLOCATE counts;

    -- Existing object grants are lost when objects are recreated; DBA reapplies approved grants.
    SELECT @sql=STRING_AGG(CONVERT(nvarchar(max),N'DROP VIEW dbo.'+QUOTENAME(name)+N';'),CHAR(10)) FROM sys.views WHERE is_ms_shipped=0;
    IF @sql IS NOT NULL EXEC sys.sp_executesql @sql;
    SELECT @sql=STRING_AGG(CONVERT(nvarchar(max),N'DROP PROCEDURE dbo.'+QUOTENAME(name)+N';'),CHAR(10)) FROM sys.procedures WHERE is_ms_shipped=0;
    IF @sql IS NOT NULL EXEC sys.sp_executesql @sql;
    SELECT @sql=STRING_AGG(CONVERT(nvarchar(max),N'ALTER TABLE '+QUOTENAME(OBJECT_SCHEMA_NAME(parent_object_id))+N'.'+QUOTENAME(OBJECT_NAME(parent_object_id))+N' DROP CONSTRAINT '+QUOTENAME(name)+N';'),CHAR(10)) FROM sys.foreign_keys;
    IF @sql IS NOT NULL EXEC sys.sp_executesql @sql;
    SELECT @sql=STRING_AGG(CONVERT(nvarchar(max),N'DROP TABLE dbo.'+QUOTENAME(name)+N';'),CHAR(10)) FROM sys.tables WHERE is_ms_shipped=0;
    IF @sql IS NOT NULL EXEC sys.sp_executesql @sql;
    SELECT @sql=STRING_AGG(CONVERT(nvarchar(max),N'DROP SEQUENCE dbo.'+QUOTENAME(name)+N';'),CHAR(10)) FROM sys.sequences;
    IF @sql IS NOT NULL EXEC sys.sp_executesql @sql;
    IF EXISTS(SELECT 1 FROM sys.tables WHERE is_ms_shipped=0) THROW 51404,'Reset incomplete.',1;
    IF @Apply=1 COMMIT ELSE ROLLBACK;
    SELECT @Apply AS COMMITTED,N'PASS' AS RESET_CHECK;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK;
    THROW;
END CATCH;
