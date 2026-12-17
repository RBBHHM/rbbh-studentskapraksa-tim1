/* Optional but required before UI administration on a brand-new installation.
   DBA fills identity of ONE authorized administrator approved by business/IAM.
   No password, Keycloak admin API, test account or email verification.
   Account links to immutable AD username on first authenticated SSO. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ExpectedDatabase sysname=N'RelatedPartiesRegDB';
DECLARE @Username nvarchar(100)=N'', @FirstName nvarchar(100)=N'', @LastName nvarchar(100)=N'', @Email nvarchar(200)=N'';
DECLARE @Apply bit=0;
IF DB_NAME()<>@ExpectedDatabase OR @@TRANCOUNT<>0 THROW 51500,'Wrong database or transaction.',1;
IF @Username=N'' OR @FirstName=N'' OR @LastName=N'' OR @Email=N'' OR @Username<>LTRIM(RTRIM(@Username))
    THROW 51501,'Supply the approved central AD identity and corporate contact details.',1;
BEGIN TRY
    BEGIN TRAN;
    IF EXISTS(SELECT 1 FROM dbo.APP_USERS) THROW 51502,'Not a new installation. Use existing administrator workflow.',1;
    DECLARE @role bigint=(SELECT ID FROM dbo.ROLES WHERE NAME=N'admin' AND IS_ACTIVE=1);
    IF @role IS NULL THROW 51503,'Admin role not seeded.',1;
    DECLARE @user bigint=NEXT VALUE FOR dbo.AppUsersIdSequence;
    INSERT dbo.APP_USERS(ID,KEYCLOAK_ID,USERNAME,FIRST_NAME,LAST_NAME,EMAIL,IS_ACTIVE,LOGIN_CONFIRMED,CREATED_AT,CREATED_BY)
      VALUES(@user,CONVERT(nvarchar(36),NEWID()),@Username,@FirstName,@LastName,LOWER(@Email),1,0,SYSUTCDATETIME(),N'dba-bootstrap');
    INSERT dbo.USER_ROLES(ID,USER_ID,ROLE_ID,IS_ACTIVE,CREATED_AT,CREATED_BY)
      VALUES(NEXT VALUE FOR dbo.UserRolesIdSequence,@user,@role,1,SYSUTCDATETIME(),N'dba-bootstrap');
    IF @Apply=1 COMMIT ELSE ROLLBACK;
    SELECT @Apply AS COMMITTED;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK;
    THROW;
END CATCH;
