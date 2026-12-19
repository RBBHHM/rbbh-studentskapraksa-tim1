using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.Sifarnici;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Localization;

namespace IntegrationTests.Infrastructure;

// Test-only initial data, using the same migration seed as a new SQL database.
// No runtime translations are resolved from this file.
internal static class FixtureLanguageBooks
{
    private sealed record SeedRow(string l, string k, string v);
    private static readonly SeedRow[] Seed = Load();

    private static SeedRow[] Load()
    {
        using var stream = typeof(BackendMessages).Assembly.GetManifestResourceStream("DatabaseOnlyLanguagePacks.json")
            ?? throw new InvalidOperationException("Database language seed is missing.");
        using var completion = typeof(BackendMessages).Assembly.GetManifestResourceStream("CompleteDatabaseLanguagePacks.json")
            ?? throw new InvalidOperationException("Complete database language seed is missing.");
        using var audit = typeof(BackendMessages).Assembly.GetManifestResourceStream("AuditLocalization20261218.json")
            ?? throw new InvalidOperationException("Audit language seed is missing.");
        var rows = JsonSerializer.Deserialize<SeedRow[]>(stream)!
            .Concat(JsonSerializer.Deserialize<SeedRow[]>(completion)!)
            .Concat(JsonSerializer.Deserialize<SeedRow[]>(audit)!).ToArray();
        var keys = rows.Where(row => row.l == "BS").Select(row => row.k).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = BackendMessages.All.Keys.Where(key => !keys.Contains(key)).ToArray();
        if (missing.Length != 0)
            throw new InvalidOperationException("Database language seed is incomplete: " + string.Join(", ", missing));
        return rows;
    }

    internal static async Task SeedAsync(ConnectedPartiesDbContext db)
    {
        if (await db.CodeListDefinitions.AnyAsync(x => x.Name == LanguageBooks.Packs)) return;
        var languages = new CodeListDefinition { Name = LanguageBooks.Languages, CreatedBy = "fixture", IsSystemRequired = true };
        var packs = new CodeListDefinition { Name = LanguageBooks.Packs, CreatedBy = "fixture", IsSystemRequired = true };
        db.CodeListDefinitions.AddRange(languages, packs);
        db.Entry(packs).Property("ColumnName13").CurrentValue = "RESOURCE_KEY";
        db.Entry(packs).Property("ColumnDescription13").CurrentValue = "Stable resource key used by the application.";
        await db.SaveChangesAsync();
        foreach (var (code, name) in new[] { ("BS", "Bosanski"), ("EN", "English"), ("DE", "Deutsch") })
            db.CodeLists.Add(new CodeList
            {
                Definition = languages, DefinitionId = languages.Id, Kategorija = languages.Name, Kod = code, Naziv = name,
                Localization = new CodeListLocalization { LanguageCode = code, ResourceKey = name },
                KreiraoKorisnik = "fixture", KreiranDatum = DateTime.UtcNow
            });
        foreach (var row in Seed)
            db.CodeLists.Add(new CodeList
            {
                Definition = packs, DefinitionId = packs.Id, Kategorija = packs.Name,
                Localization = new CodeListLocalization { LanguageCode = row.l, ResourceKey = row.k, ResourceLabel = row.v },
                KreiraoKorisnik = "fixture", KreiranDatum = DateTime.UtcNow
            });
        await db.SaveChangesAsync();
    }
}
