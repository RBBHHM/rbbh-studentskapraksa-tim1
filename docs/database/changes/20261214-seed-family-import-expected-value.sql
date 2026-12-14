SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @packs bigint = (
        SELECT ID FROM dbo.CODELIST_DEFINITIONS WITH (UPDLOCK, HOLDLOCK)
        WHERE NAME = N'LANGUAGE_PACKS'
    );
    IF @packs IS NULL
        THROW 50001, N'LANGUAGE_PACKS must exist before this update.', 1;

    DECLARE @labels TABLE (
        LanguageCode nvarchar(10), ResourceKey nvarchar(200), Label nvarchar(4000)
    );
    INSERT @labels VALUES
        (N'BS', N'import.family-expected-value', N'Za člana uže porodice unesite „{0}“ ili ostavite ćeliju praznu.'),
        (N'EN', N'import.family-expected-value', N'For an immediate family member, enter “{0}” or leave this cell blank.'),
        (N'DE', N'import.family-expected-value', N'Geben Sie für ein Mitglied der Kernfamilie „{0}“ ein oder lassen Sie die Zelle leer.');

    UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
    FROM dbo.CODELIST_VALUES AS entry
    JOIN @labels AS seed ON entry.ID12 = seed.LanguageCode AND entry.ID13 = seed.ResourceKey
    WHERE entry.DEFINITION_ID = @packs
        AND (entry.ID16 = seed.ResourceKey OR NULLIF(LTRIM(RTRIM(entry.ID16)), N'') IS NULL);
    DECLARE @updated int = @@ROWCOUNT;

    INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
    SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Legal import', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
    FROM @labels AS seed
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.CODELIST_VALUES
        WHERE DEFINITION_ID = @packs AND ID12 = seed.LanguageCode AND ID13 = seed.ResourceKey
    );

    IF @@ROWCOUNT > 0 OR @updated > 0
        UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
