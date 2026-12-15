using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.Sifarnici;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Localization;

namespace IntegrationTests.Infrastructure;

// Test-only initial data. All runtime reads still go through the real codebook catalog.
internal static class FixtureLanguageBooks
{
    internal static async Task SeedAsync(ConnectedPartiesDbContext db)
    {
        if (await db.CodeListDefinitions.AnyAsync(x => x.Name == LanguageBooks.Packs)) return;
        var languages = new CodeListDefinition { Name = LanguageBooks.Languages, CreatedBy = "fixture" };
        var packs = new CodeListDefinition { Name = LanguageBooks.Packs, CreatedBy = "fixture" };
        db.CodeListDefinitions.AddRange(languages, packs);
        await db.SaveChangesAsync();
        db.CodeLists.Add(new CodeList
        {
            Definition = languages, DefinitionId = languages.Id, Kategorija = languages.Name, Kod = "BS", Naziv = "Bosanski",
            Localization = new CodeListLocalization { LanguageCode = "BS", ResourceKey = "Bosanski" },
            KreiraoKorisnik = "fixture", KreiranDatum = DateTime.UtcNow
        });
        foreach (var (key, label) in BackendMessages.All)
            db.CodeLists.Add(new CodeList
            {
                Definition = packs, DefinitionId = packs.Id, Kategorija = packs.Name, Kod = Guid.NewGuid().ToString("N"), Naziv = key,
                Localization = new CodeListLocalization { LanguageCode = "BS", ResourceKey = key, ResourceLabel = label },
                KreiraoKorisnik = "fixture", KreiranDatum = DateTime.UtcNow
            });
        await db.SaveChangesAsync();
    }
}
