using System.Text.RegularExpressions;
using RBBH.RelatedPartiesRegister.Web.Api;

namespace RBBH.RelatedPartiesRegister.Web.Components.Registry;

// Formats registry validation responses for the import result dialog.
public static class ImportFeedback
{
    public static string Format(RegistryImportIssue issue, AppText text)
    {
        var (field, message) = Describe(issue, text);
        return field is null
            ? text.Format("import.row-detail", issue.Row, message)
            : text.Format("import.row-field-error", issue.Row, field, message);
    }

    public static (string? Field, string Message) Describe(RegistryImportIssue issue, AppText text)
    {
        var field = issue.Field switch
        {
            "name" => "legal.name",
            "taxNumber" => "legal.tax",
            "maticniBroj" or "matbroj" => "legal.registration",
            "gccNumber" => "legal.gcc",
            "isLargeExposure" => "legal.large-exposure",
            "firstName" => "person.first-name",
            "lastName" => "person.last-name",
            "residency" => "person.residency",
            "jmbg" => "person.jmbg",
            "passportNumber" => "person.passport",
            "fbaId" => "person.fba",
            "basisOfConnection" or "relationBasis" => "person.basis",
            "specialRelationBasis" => "person.special-basis",
            "dateFrom" => "person.from",
            "dateTo" => "person.to",
            "hasFamilyMembers" => "person.family-members",
            "declarationNoFamilyMembers" => "person.no-family",
            "connectedWithBank" => "person.connected-bank",
            "specialRelationshipWithBank" => "person.special-bank",
            "specialContract" => "person.contract",
            "malusClawback" => "person.malus",
            "isIdentifiedStaff" => "person.staff",
            "relatedToPersonId" => "person.related-to",
            _ => null
        };
        var label = field is null ? null : text[field];
        var residency = (issue.Code, issue.Message) switch
        {
            ("validation.registry.fba.resident.forbidden", _) or
                (_, "validation.registry.fba.resident.forbidden") => "person.resident",
            ("validation.registry.tax.nonresident.forbidden", _) or
                (_, "validation.registry.tax.nonresident.forbidden") => "person.nonresident",
            _ => null
        };
        if (residency is not null)
        {
            const string key = "import.clear-identifier";
            var instruction = Translation(text, key) is null
                ? $"{text["common.delete"]} ({text[residency]})."
                : text.Format(key, text[residency]);
            return (label, instruction);
        }

        if (issue.Code is "import.family_flag_yes" or "import.family_flag_no")
        {
            var expected = text[issue.Code == "import.family_flag_yes" ? "common.yes" : "common.no"];
            const string key = "import.family-expected-value";
            return (label, Translation(text, key) is null
                ? $"{text["person.family"]} → {expected}"
                : text.Format(key, expected));
        }

        var message = issue.Message ?? string.Empty;
        var bankResource = (issue.Code, message) switch
        {
            ("registry.bank_customer_not_found", _) or (_, "errors.registry.bank.customer.not.found") =>
                "legal.bank-customer-not-found",
            ("registry.bank_tax_not_found", _) or (_, "errors.registry.bank.tax.not.found") =>
                "errors.registry.bank.tax.not.found",
            ("registry.bank_tax_mismatch", _) or (_, "errors.registry.bank.tax.mismatch") =>
                "legal.bank-tax-mismatch",
            ("registry.bank_name_mismatch", _) or (_, "errors.registry.bank.name.mismatch") =>
                "legal.bank-name-mismatch",
            ("registry.gcc_required", _) => "legal.gcc-required",
            ("registry.invalid_gcc", _) => "legal.validation.gcc",
            ("registry.unknown_gcc", _) => "legal.gcc-not-found",
            ("bank_reference.ambiguous", _) => "legal.bank-ambiguous",
            _ => null
        };
        if (bankResource is not null)
            message = Translation(text, bankResource) ?? message;

        string? detail = message;
        if (string.IsNullOrWhiteSpace(message) ||
            Regex.IsMatch(message, @"^(?:validation|workbook|errors)(?:\.[a-z0-9-]+)+$"))
        {
            detail = Translation(text, message);
            detail ??= message switch
            {
                "validation.registry.registration.digits" or "validation.registry.registration.length" =>
                    Translation(text, "legal.validation.registration"),
                "errors.registry.bank.tax.not.found" =>
                    Translation(text, "errors.registry.legal.not.found"),
                "validation.tax.format" or "validation.tax.checksum" =>
                    Translation(text, "legal.validation.tax"),
                "validation.registry.legal.tax.duplicate" or "validation.registry.legal.fba.duplicate" =>
                    Translation(text, "validation.duplicate"),
                _ when message.EndsWith(".required", StringComparison.Ordinal) =>
                    Translation(text, "validation.required"),
                _ => null
            };
        }

        if ((issue.Field is "matbroj" or "maticniBroj") &&
            Translation(text, "import.registration-optional") is { } registrationGuidance)
            detail = detail is null ? registrationGuidance : $"{detail} {registrationGuidance}";

        return (label, detail ?? text["errors.validation"]);
    }

    private static string? Translation(AppText text, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var value = text[key];
        return string.IsNullOrWhiteSpace(value) || value == key ? null : value;
    }

    public static string Format(string error, AppText text, IReadOnlyList<string> columnKeys)
    {
        error ??= string.Empty;
        var count = Regex.Match(error, @"^Excel predložak mora sadržavati tačno ([0-9]+) kolona, a pronađeno je ([0-9]+)\.");
        if (count.Success) return text.Format("import.column-count", count.Groups[1].Value, count.Groups[2].Value);
        var header = Regex.Match(error, @"^Kolona ([A-Z]{1,3}) ima neispravno zaglavlje\.");
        if (header.Success)
        {
            var column = header.Groups[1].Value;
            var index = column.Aggregate(0, (value, character) => value * 26 + character - 'A' + 1) - 1;
            if (index >= 0 && index < columnKeys.Count)
                return text.Format("import.header-error", column, text[columnKeys[index]]);
        }
        if (error.StartsWith("Excel datoteka je prazna.", StringComparison.Ordinal)) return text["import.empty-file"];
        if (error.StartsWith("Excel datoteka nema nijedan red podataka", StringComparison.Ordinal)) return text["import.no-rows"];
        var rows = Regex.Match(error, @"^Excel datoteka sadrži ([0-9]+) redova\. Dozvoljeno je najviše ([0-9]+)");
        if (rows.Success) return text.Format("import.row-limit", rows.Groups[1].Value, rows.Groups[2].Value);
        var row = Regex.Match(error, @"^(?:Red|Row)\s+([0-9]+):\s*(.*)$");
        if (row.Success)
        {
            var message = row.Groups[2].Value;
            var field = KnownField(message);
            if (field is { } known)
                return text.Format("import.row-field-error", row.Groups[1].Value, text[known.Field], text[known.Validation]);
            return text.Format("import.row-error", row.Groups[1].Value);
        }
        return text["import.schema-error"];
    }

    private static (string Field, string Validation)? KnownField(string message)
    {
        if (message == "Ime je obavezno.") return ("person.first-name", "validation.required");
        if (message == "Prezime je obavezno.") return ("person.last-name", "validation.required");
        if (message.StartsWith("Ime mora sadržavati", StringComparison.Ordinal)) return ("person.first-name", "validation.name");
        if (message.StartsWith("Prezime mora sadržavati", StringComparison.Ordinal)) return ("person.last-name", "validation.name");
        if (message == "Fizičko lice s ovim JMBG-om već postoji.") return ("person.jmbg", "validation.duplicate");
        if (message == "Fizičko lice s ovim FBA ID-em već postoji.") return ("person.fba", "validation.duplicate");
        if (message.StartsWith("JMBG ", StringComparison.Ordinal)) return ("person.jmbg", "validation.jmbg");
        if (message.StartsWith("Broj pasoša ", StringComparison.Ordinal)) return ("person.passport", "validation.passport");
        if (message.StartsWith("FBA ID ", StringComparison.Ordinal)) return ("person.fba", "validation.fba");
        if (message.StartsWith("Rezidentnost mora biti", StringComparison.Ordinal)) return ("person.residency", "validation.required");
        if (message.StartsWith("Datum do ne može", StringComparison.Ordinal)) return ("person.to", "validation.date-order");
        if (message.StartsWith("Datum početka", StringComparison.Ordinal)) return ("person.from", "validation.date");
        if (message.StartsWith("Datum završetka", StringComparison.Ordinal)) return ("person.to", "validation.date");
        if (message.StartsWith("Osnov povezanosti je", StringComparison.Ordinal)) return ("person.basis", "validation.required");
        if (message.StartsWith("Opis osnova povezanosti je", StringComparison.Ordinal)) return ("person.description", "validation.required");
        if (message.StartsWith("Osnov posebnog odnosa je", StringComparison.Ordinal)) return ("person.special-basis", "validation.required");
        return null;
    }
}
