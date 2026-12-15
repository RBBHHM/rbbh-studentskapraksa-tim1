using RBBH.RelatedPartiesRegister.Web.Api;
using Moq;
using RBI.Localization;
using RBBH.RelatedPartiesRegister.Web.Components;
using RBBH.RelatedPartiesRegister.Web.Components.Registry;

namespace Web.Blazor.Tests;

public sealed class ImportFeedbackTests
{
    private static AppText Text(IReadOnlyDictionary<string, string>? labels = null)
    {
        var values = new Dictionary<string, string>
        {
            ["import.row-limit"] = "import.row-limit:{0}|{1}",
            ["import.column-count"] = "import.column-count:{0}|{1}",
            ["import.header-error"] = "import.header-error:{0}|{1}",
            ["import.row-field-error"] = "import.row-field-error:{0}|{1}|{2}",
            ["import.row-error"] = "import.row-error:{0}"
        };
        if (labels is not null)
            foreach (var (key, label) in labels) values[key] = label;
        var api = new Mock<ILocalizationApi>();
        api.Setup(item => item.LanguagesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeLanguages([new("BS", "Bosanski")]));
        api.Setup(item => item.ResourcesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeResourcePack("BS", "BS", "fixture",
                values.Select(item => new RuntimeResource(item.Key, item.Value, null, null)).ToArray()));
        var runtime = new RuntimeResources(api.Object);
        runtime.EnsureAsync().GetAwaiter().GetResult();
        return new(Mock.Of<IRbiLocalizer>(), runtime);
    }

    [Theory]
    [InlineData("fbaId", "validation.registry.fba.resident.forbidden", "FBA ID", "Rezident")]
    [InlineData("taxNumber", "validation.registry.tax.nonresident.forbidden", "Porezni broj", "Nerezident")]
    public void ForbiddenIdentifierExplainsWhatToClearEvenWithAnOlderPack(
        string field, string code, string label, string residency)
    {
        var labels = new Dictionary<string, string>
        {
            ["person.fba"] = "FBA ID",
            ["legal.tax"] = "Porezni broj",
            ["common.delete"] = "Obriši",
            ["person.resident"] = "Rezident",
            ["person.nonresident"] = "Nerezident"
        };
        var issue = new RBBH.RelatedPartiesRegister.Web.Api.RegistryImportIssue(3, field, code, "Older API wording.");

        Assert.Equal((label, $"Obriši ({residency})."), ImportFeedback.Describe(issue, Text(labels)));

        labels["import.clear-identifier"] = "import.clear-identifier:{0}";
        Assert.Equal((label, $"import.clear-identifier:{residency}"), ImportFeedback.Describe(issue, Text(labels)));
    }

    [Theory]
    [InlineData("registry.bank_tax_not_found", "errors.registry.bank.tax.not.found", "errors.registry.bank.tax.not.found",
        "Porezni broj nije pronađen u evidenciji banke.")]
    [InlineData("registry.bank_tax_mismatch", "errors.registry.bank.tax.mismatch", "legal.bank-tax-mismatch",
        "Porezni broj ne odgovara odabranom klijentu banke.")]
    [InlineData("registry.bank_tax_mismatch", "", "legal.bank-tax-mismatch",
        "Porezni broj ne odgovara odabranom klijentu banke.")]
    [InlineData("validation.invalid", "errors.registry.bank.tax.mismatch", "legal.bank-tax-mismatch",
        "Porezni broj ne odgovara odabranom klijentu banke.")]
    [InlineData("validation.invalid", "validation.registry.legal.tax.duplicate", "validation.duplicate",
        "Zapis s ovom identifikacijom već postoji.")]
    [InlineData("validation.invalid", "validation.tax.checksum", "legal.validation.tax",
        "Provjerite kontrolnu cifru.")]
    [InlineData("validation.invalid", "errors.unrecognized.code", "errors.validation",
        "Provjerite unesene podatke.")]
    public void TaxIssueAlwaysDisplaysALocalizedReason(string code, string apiMessage, string resource, string expected)
    {
        var labels = new Dictionary<string, string>
        {
            ["legal.tax"] = "Porezni broj",
            [resource] = expected
        };
        var issue = new RBBH.RelatedPartiesRegister.Web.Api.RegistryImportIssue(3, "taxNumber", code, apiMessage);

        Assert.Equal(("Porezni broj", expected), ImportFeedback.Describe(issue, Text(labels)));
    }

    [Fact]
    public void InvalidRegistrationExplainsThatAnOptionalValueCanBeCleared()
    {
        var labels = new Dictionary<string, string>
        {
            ["legal.registration"] = "Matični broj",
            ["import.registration-optional"] = "Ispravite vrijednost ili obrišite unos ako nemate matični broj."
        };
        var issue = new RBBH.RelatedPartiesRegister.Web.Api.RegistryImportIssue(
            3, "maticniBroj", "validation.invalid", "Unesite samo cifre.");
        Assert.Equal(("Matični broj", "Unesite samo cifre. Ispravite vrijednost ili obrišite unos ako nemate matični broj."),
            ImportFeedback.Describe(issue, Text(labels)));
    }

    [Theory]
    [InlineData("Excel predložak mora sadržavati tačno 15 kolona, a pronađeno je 1. Nemojte dodavati...", "import.column-count:15|1")]
    [InlineData("Kolona A ima neispravno zaglavlje. Očekivano je 'Ime', a pronađeno 'private-marker'.", "import.header-error:A|person.first-name")]
    [InlineData("Excel datoteka je prazna. Additional private-marker", "import.empty-file")]
    [InlineData("Excel datoteka nema nijedan red podataka ispod zaglavlja.", "import.no-rows")]
    [InlineData("Excel datoteka sadrži 6000 redova. Dozvoljeno je najviše 5000 redova po uvozu.", "import.row-limit:6000|5000")]
    [InlineData("Red 4: Ime je obavezno.", "import.row-field-error:4|person.first-name|validation.required")]
    [InlineData("Red 5: Fizičko lice s ovim JMBG-om već postoji.", "import.row-field-error:5|person.jmbg|validation.duplicate")]
    [InlineData("Red 6: SQL private-marker stacktrace", "import.row-error:6")]
    [InlineData("SQL private-marker stacktrace", "import.schema-error")]
    public void KnownValidationIsActionableAndUnknownOrSensitiveTextIsNeverEchoed(string error, string expected)
    {
        var result = ImportFeedback.Format(error, Text(), ["person.first-name"]);
        Assert.Equal(expected, result); Assert.DoesNotContain("private-marker", result);
    }
}
