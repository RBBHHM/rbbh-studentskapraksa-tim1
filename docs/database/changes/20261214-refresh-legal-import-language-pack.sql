-- Synchronize legal-person import messages from the two EF migrations.
-- Run against the RelatedPartiesRegDB database.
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
        LanguageCode nvarchar(10),
        ResourceKey nvarchar(200),
        OriginalLabel nvarchar(4000),
        PreviousLabel nvarchar(4000),
        Label nvarchar(4000),
        PRIMARY KEY (LanguageCode, ResourceKey)
    );
    INSERT @labels VALUES
        (N'BS', N'validation.registry.fba.resident.forbidden', N'FBA ID se ne smije popuniti za rezidentno pravno lice.', N'Za rezidentno pravno lice ostavite FBA ID prazan. FBA ID se unosi za nerezidenta.', N'Ostavite prazno za rezidenta.'),
        (N'BS', N'validation.tax.format', N'Porezni broj mora biti 13-cifreni broj (npr. 1234567890123).', N'Porezni broj mora imati 13 cifara. Unesite sve cifre bez razmaka.', N'Unesite 13 cifara.'),
        (N'BS', N'validation.tax.checksum', N'Kontrolna cifra poreskog broja nije validna.', N'Kontrolna cifra poreznog broja nije ispravna. Provjerite broj u evidenciji.', N'Neispravna kontrolna cifra.'),
        (N'EN', N'validation.registry.fba.resident.forbidden', NULL, N'Leave FBA ID blank for a resident legal entity. FBA ID is entered for a non-resident.', N'Leave blank for a resident.'),
        (N'EN', N'validation.tax.format', NULL, N'The tax number must contain 13 digits. Enter all digits without spaces.', N'Enter 13 digits.'),
        (N'EN', N'validation.tax.checksum', NULL, N'The tax number check digit is invalid. Check the number against the registry.', N'Invalid check digit.'),
        (N'DE', N'validation.registry.fba.resident.forbidden', NULL, N'Lassen Sie die FBA-ID für ein ansässiges Unternehmen leer. Sie wird für nicht ansässige Unternehmen erfasst.', N'Für Gebietsansässige leer lassen.'),
        (N'DE', N'validation.tax.format', NULL, N'Die Steuernummer muss aus 13 Ziffern bestehen. Geben Sie alle Ziffern ohne Leerzeichen ein.', N'13 Ziffern eingeben.'),
        (N'DE', N'validation.tax.checksum', NULL, N'Die Prüfziffer der Steuernummer ist ungültig. Prüfen Sie die Nummer im Register.', N'Ungültige Prüfziffer.');

    UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
    FROM dbo.CODELIST_VALUES AS entry
    JOIN @labels AS seed ON entry.ID12 = seed.LanguageCode AND entry.ID13 = seed.ResourceKey
    WHERE entry.DEFINITION_ID = @packs
      AND (entry.ID16 IN (seed.OriginalLabel, seed.PreviousLabel, seed.ResourceKey)
           OR NULLIF(LTRIM(RTRIM(entry.ID16)), N'') IS NULL);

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
