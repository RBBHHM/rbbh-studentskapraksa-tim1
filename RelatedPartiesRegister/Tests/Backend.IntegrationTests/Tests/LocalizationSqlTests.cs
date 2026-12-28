using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Tests.Users;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace IntegrationTests.Tests;

public sealed class LocalizationSqlTests : LocalizationFixture
{
    protected override bool UseSql => true;

    [SqlServerFact]
    public async Task LanguageCatalogAcceptsLegacyValuesWithMixedColumnCollations()
    {
        await InDatabase(db => db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE dbo.CODELIST_VALUES ALTER COLUMN ID17 nvarchar(4000) COLLATE SQL_Latin1_General_CP1_CI_AS NULL;
            UPDATE item SET ID12 = NULL, ID13 = NULL, ID17 = N'English (legacy)'
            FROM dbo.CODELIST_VALUES AS item
            INNER JOIN dbo.CODELIST_DEFINITIONS AS definition ON definition.ID = item.DEFINITION_ID
            WHERE definition.NAME = 'LANGUAGES' AND item.ID15 = 'EN';
            """));

        var catalog = await Client.GetFromJsonAsync<JsonElement>("/api/localization/languages");
        Assert.Contains(catalog.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("code").GetString() == "EN" && item.GetProperty("name").GetString() == "English (legacy)");
        Assert.Equal(HttpStatusCode.NoContent, (await Client.PutAsJsonAsync(
            "/api/localization/resources/EN/mixed.collation.label", new { label = "Works" })).StatusCode);
        var pack = await Pack("EN");
        Assert.Contains(pack.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("resourceKey").GetString() == "mixed.collation.label");
        using var template = await Client.GetAsync("/api/code-lists/LANGUAGE_PACKS/csv-template");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
    }

    [SqlServerFact]
    public async Task MigratedCatalogHasThreeLanguagesAndRuntimeVersionsInvalidateAcrossScopes()
    {
        var languages = await Client.GetFromJsonAsync<JsonElement>("/api/localization/languages");
        Assert.Equal(new[] { "BS", "DE", "EN" }, languages.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("code").GetString()).Order());
        var initial = await Pack("DE");
        Assert.Contains(initial.GetProperty("items").EnumerateArray(), row => row.GetProperty("resourceKey").GetString() == "errors.request.invalid.title" && row.GetProperty("label").GetString() == "Die Anfrage ist ungültig.");
        Assert.Equal(HttpStatusCode.NoContent, (await Client.PutAsJsonAsync("/api/localization/resources/BS/new.runtime.label", new { label = "Runtime" })).StatusCode);
        var changed = await Pack("DE"); Assert.NotEqual(initial.GetProperty("version").GetString(), changed.GetProperty("version").GetString());
        Assert.Contains(changed.GetProperty("items").EnumerateArray(), row => row.GetProperty("resourceKey").GetString() == "new.runtime.label" && row.GetProperty("label").GetString() == "Runtime");
    }
    [SqlServerFact]
    public async Task FrontendResourcesAreEditableFromAllThreeRuntimeLanguageCodebooks()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "RelatedPartiesRegister", "RelatedPartiesRegister.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        foreach (var language in new[] { "BS", "EN", "DE" })
        {
            using var catalog = JsonDocument.Parse(File.ReadAllText(
                Path.Combine(root.FullName, "RelatedPartiesRegisterPortal", "Tests", "Fixtures", "Localization", language.ToLowerInvariant() + ".json")));
            var expected = catalog.RootElement.GetProperty("translations").EnumerateObject()
                .Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
            Assert.NotEmpty(expected);
            var response = await Pack(language);
            var actual = response.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("resourceKey").GetString()!).ToHashSet(StringComparer.Ordinal);
            Assert.Empty(expected.Except(actual));
        }
        await InDatabase(async db =>
        {
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
                SELECT COUNT(*) AS [Value] FROM dbo.CODELIST_VALUES AS value
                LEFT JOIN dbo.CODELIST_DEFINITIONS AS definition ON definition.ID = value.DEFINITION_ID
                WHERE definition.ID IS NULL
                """).SingleAsync());
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
                SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = 'CODE_LIST_LOCALIZATION'
                """).SingleAsync());
        });
        var before = await Pack("DE");
        var prior = before.GetProperty("version").GetString();
        Assert.Equal(HttpStatusCode.NoContent, (await Client.PutAsJsonAsync(
            "/api/localization/resources/DE/guide.title", new { label = "Genehmigter deutscher Text" })).StatusCode);
        var changed = await Pack("DE");
        Assert.NotEqual(prior, changed.GetProperty("version").GetString());
        Assert.Contains(changed.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("resourceKey").GetString() == "guide.title" &&
            item.GetProperty("label").GetString() == "Genehmigter deutscher Text");
    }

    [SqlServerFact]
    public async Task ResourceAndVersionRollbackWhenAuditFails()
    {
        var before = await Pack("BS");
        await InDatabase(db => db.Database.ExecuteSqlRawAsync("CREATE TRIGGER FixtureRejectResourceAudit ON AUDIT_LOGS AFTER INSERT AS BEGIN THROW 51000, 'fixture failure', 1; END"));
        Assert.Equal(HttpStatusCode.InternalServerError, (await Client.PutAsJsonAsync("/api/localization/resources/BS/rollback.resource", new { label = "No" })).StatusCode);
        var after = await Pack("BS"); Assert.Equal(before.GetProperty("version").GetString(), after.GetProperty("version").GetString());
        await InDatabase(async db => { Assert.False(await db.CodeLists.AnyAsync(row => row.Localization != null && row.Localization.ResourceKey == "rollback.resource")); Assert.Empty(db.AuditLogs); });
    }
    [SqlServerFact]
    public async Task BatchedCodebookImportRollsBackEveryValueIfAuditCannotBePersisted()
    {
        byte[] bytes;
        using (var workbook = new ClosedXML.Excel.XLWorkbook())
        {
            var sheet = workbook.AddWorksheet("Values"); sheet.Cell(1, 1).Value = "Value";
            sheet.Cell(2, 1).Value = "One"; sheet.Cell(3, 1).Value = "Two";
            using var stream = new MemoryStream(); workbook.SaveAs(stream); bytes = stream.ToArray();
        }
        await InDatabase(db => db.Database.ExecuteSqlRawAsync("CREATE TRIGGER FixtureRejectImportAudit ON AUDIT_LOGS AFTER INSERT AS BEGIN THROW 51000, 'fixture failure', 1; END"));
        using var form = new MultipartFormDataContent(); form.Add(new ByteArrayContent(bytes), "file", "values.xlsx");
        Assert.Equal(HttpStatusCode.InternalServerError, (await Client.PostAsync("/api/code-lists/ImportRollback/import?dryRun=false", form)).StatusCode);
        await InDatabase(async db => { Assert.False(await db.CodeLists.AnyAsync(row => row.Definition!.Name == "ImportRollback")); Assert.False(await db.CodeListDefinitions.AnyAsync(row => row.Name == "ImportRollback")); Assert.Empty(db.AuditLogs); });
    }

    [SqlServerFact]
    public async Task ConcurrentNormalizedCodeCreationAllowsOneValueAndOneAudit()
    {
        var body = new { kategorija = "Race", kod = "VALUE", naziv = "Fixture" };
        var responses = await Task.WhenAll(Client.PostAsJsonAsync("/api/code-lists", body), Client.PostAsJsonAsync("/api/code-lists", body));
        Assert.Single(responses, row => row.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(row => row.StatusCode != HttpStatusCode.Created), row => Assert.Contains(row.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.Conflict }));
        await InDatabase(async db => { Assert.Single(await db.CodeLists.Where(row => row.Definition!.Name == "Race").ToListAsync()); Assert.Single(await db.AuditLogs.ToListAsync()); });
    }
    [SqlServerFact]
    public async Task PopulatedUpgradeRejectsDuplicateKeysWithoutDeletingLegacyValues()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable))
        { InitialCatalog = "RBBH_CODEBOOK_PREFLIGHT_" + Guid.NewGuid().ToString("N") };
        await using var db = new ConnectedPartiesDbContext(new DbContextOptionsBuilder<ConnectedPartiesDbContext>().UseSqlServer(connection.ConnectionString).Options);
        try
        {
            await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(row => row.EndsWith("_EnforceNormalizedApplicationUsers")));
            await db.Database.ExecuteSqlRawAsync("INSERT CodeLists (Kategorija,Kod,Naziv,Aktivan,KreiranDatum,KreiraoKorisnik) VALUES ('Category','CODE',N'First',1,SYSUTCDATETIME(),'fixture'),('Category',' code ',N'Legacy inactive',0,SYSUTCDATETIME(),'fixture')");
            var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.MigrateAsync()); Assert.Equal(51004, error.Number);
            await using var sql = new SqlConnection(connection.ConnectionString); await sql.OpenAsync();
            await using var count = sql.CreateCommand(); count.CommandText = "SELECT COUNT(*) FROM CodeLists";
            Assert.Equal(2, Convert.ToInt32(await count.ExecuteScalarAsync()));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
