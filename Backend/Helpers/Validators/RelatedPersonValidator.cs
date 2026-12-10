using RBBH.ConnectedParties.DL.DTO.RelatedPersons;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.Helpers.Validators;

namespace RBBH.ConnectedParties.Helpers.Validators;

/// <summary>
/// Poslovna pravila validacije za modul "Povezana fizička lica i članovi porodice".
///
/// Pravila:
/// - Rezident: JMBG je obavezan i mora biti 13 cifara s ispravnom kontrolnom cifrom (<see cref="JMBGValidator"/>).
/// - Nerezident: JMBG nije obavezan; obavezni su broj pasoša i numerički FBA ID.
/// - Ako je JMBG unesen (bez obzira na rezidentnost), mora biti validan.
/// - Ako "Izjava o nepostojanju članova porodice" = DA, unos članova porodice nije dozvoljen.
/// </summary>
public static class RelatedPersonValidator
{
    /// <summary>
    /// Validira identifikacione podatke (JMBG / pasoš / FBA ID) u skladu s rezidentnošću.
    /// Vraća poruku greške ili null ako je validno.
    /// </summary>
    public static string? ValidateIdentification(ResidencyType residency, string? jmbg, string? passportNumber, string? fbaId)
    {
        return IdentificationErrors(residency, jmbg, passportNumber, fbaId, requireBoth: false)
            .Select(issue => issue.Message).FirstOrDefault();
    }

    private static bool InvalidFba(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), @"^[0-9]{1,10}$");

    private static bool InvalidPassport(string value) =>
        !System.Text.RegularExpressions.Regex.IsMatch(value.Trim(), @"^[A-Za-z0-9][A-Za-z0-9-]{4,19}$");

    internal static IEnumerable<(string Field, string Message)> ValidateLinkIdentifiers(string jmbg, string passport, string fbaId)
    {
        if (!string.IsNullOrWhiteSpace(jmbg))
        {
            string? message = null;
            try { JMBGValidator.ValidateJMBG(jmbg); }
            catch (Exceptions.ValidationException error) { message = error.ErrorMessage; }
            if (message is not null) yield return ("relatedPersonJmbg", message);
        }
        if (!string.IsNullOrWhiteSpace(passport) && InvalidPassport(passport))
            yield return ("relatedPersonPassport", BackendMessages.Message("validation.person.passport.format"));
        if (InvalidFba(fbaId))
            yield return ("relatedPersonFbaId", BackendMessages.Message("validation.registry.fba.digits"));
    }

    private static IEnumerable<(string Field, string Message)> IdentificationErrors(
        ResidencyType residency, string? jmbg, string? passportNumber, string? fbaId, bool requireBoth)
    {
        if (InvalidFba(fbaId))
            yield return ("fbaId", BackendMessages.Message("validation.registry.fba.digits"));
        if (residency is not (ResidencyType.Resident or ResidencyType.NonResident))
        {
            yield return ("residency", BackendMessages.Message("validation.person.residency.selection"));
            yield break;
        }

        if (string.IsNullOrWhiteSpace(jmbg))
        {
            if (residency == ResidencyType.Resident)
                yield return ("jmbg", BackendMessages.Message("validation.person.jmbg.resident.required"));
        }
        else
        {
            string? error = null;
            try { JMBGValidator.ValidateJMBG(jmbg); }
            catch (Exceptions.ValidationException exception) { error = exception.ErrorMessage; }
            if (error is not null) yield return ("jmbg", error);
        }

        if (residency != ResidencyType.NonResident) yield break;
        if (requireBoth)
        {
            if (string.IsNullOrWhiteSpace(passportNumber))
                yield return ("passportNumber", BackendMessages.Message("validation.person.passport.required"));
            if (string.IsNullOrWhiteSpace(fbaId))
                yield return ("fbaId", BackendMessages.Message("validation.person.fba.required"));
        }
        else if (string.IsNullOrWhiteSpace(passportNumber) && string.IsNullOrWhiteSpace(fbaId))
            yield return ("passportNumber", BackendMessages.Message("validation.person.nonresident.identity"));
    }

    /// <summary>
    /// Validira datumski period povezanosti (DateFrom/DateTo).
    /// </summary>
    public static string? ValidateDateRange(DateTime? dateFrom, DateTime? dateTo)
    {
        if (dateFrom.HasValue && dateTo.HasValue && dateTo.Value < dateFrom.Value)
            return BackendMessages.Message("validation.person.date.order");

        return null;
    }

    /// <summary>
    /// Provjerava da li je dozvoljen unos člana porodice za dato matično lice,
    /// na osnovu izjave o nepostojanju članova porodice.
    /// </summary>
    public static string? ValidateCanAddFamilyMember(RelatedPerson relatedPerson)
    {
        if (relatedPerson.DeclarationNoFamilyMembers)
            return BackendMessages.Message("validation.family.declaration");

        return null;
    }

    /// <summary>
    /// Validira identifikacione podatke za DTO kreiranja povezanog fizičkog lica.
    /// </summary>
    public static string? Validate(CreateRelatedPersonDTO dto) =>
        ValidateFields(dto).Select(issue => issue.Message).FirstOrDefault();

    internal static IEnumerable<(string Field, string Message)> ValidateFields(CreateRelatedPersonDTO dto,
        bool validateIdentity = true, bool validateStart = true, bool validateEnd = true,
        bool validateStaff = true, bool validateLink = true)
    {
        foreach (var issue in PersonFieldErrors(dto.FirstName, dto.LastName, dto.PassportNumber))
            yield return issue;

        if (validateIdentity)
        {
            foreach (var issue in IdentificationErrors(dto.Residency, dto.JMBG, dto.PassportNumber, dto.FBAId, requireBoth: true))
                yield return issue;
        }
        else if (InvalidFba(dto.FBAId))
            yield return ("fbaId", BackendMessages.Message("validation.registry.fba.digits"));

        foreach (var issue in BusinessFieldErrors(dto.RelationBasis, dto.SpecialRelationBasis, dto.IsIdentifiedStaff,
                     dto.RelatedToPersonId, dto.DateFrom, dto.DateTo, validateStart, validateEnd, validateStaff, validateLink))
            yield return issue;
    }

    /// <summary>
    /// Validira identifikacione podatke za DTO izmjene povezanog fizičkog lica.
    /// </summary>
    public static string? Validate(UpdateRelatedPersonDTO dto)
    {
        var personError = ValidatePersonFields(dto.FirstName, dto.LastName, dto.PassportNumber);
        if (personError is not null) return personError;
        var idError = ValidateIdentification(dto.Residency, dto.JMBG, dto.PassportNumber, dto.FBAId);
        if (idError is not null) return idError;

        var nonResidentError = ValidateMainNonResident(dto.Residency, dto.PassportNumber, dto.FBAId);
        if (nonResidentError is not null) return nonResidentError;

        return ValidateBusinessFields(dto.RelationBasis,
            dto.SpecialRelationBasis, dto.IsIdentifiedStaff, dto.RelatedToPersonId,
            dto.DateFrom, dto.DateTo);
    }

    /// <summary>
    /// Validira identifikacione podatke za DTO kreiranja člana porodice.
    /// </summary>
    public static string? Validate(CreateFamilyMemberDTO dto)
    {
        return ValidatePersonFields(dto.FirstName, dto.LastName, dto.PassportNumber)
            ?? ValidateIdentification(dto.Residency, dto.JMBG, dto.PassportNumber, dto.FBAId)
            ?? (!string.IsNullOrWhiteSpace(dto.FBAId) && !System.Text.RegularExpressions.Regex.IsMatch(dto.FBAId.Trim(), @"^[0-9]{1,10}$")
                ? BackendMessages.Message("validation.registry.fba.digits") : null);
    }

    /// <summary>
    /// Validira identifikacione podatke za DTO izmjene člana porodice.
    /// </summary>
    public static string? Validate(UpdateFamilyMemberDTO dto)
    {
        return ValidatePersonFields(dto.FirstName, dto.LastName, dto.PassportNumber)
            ?? ValidateIdentification(dto.Residency, dto.JMBG, dto.PassportNumber, dto.FBAId)
            ?? (!string.IsNullOrWhiteSpace(dto.FBAId) && !System.Text.RegularExpressions.Regex.IsMatch(dto.FBAId.Trim(), @"^[0-9]{1,10}$")
                ? BackendMessages.Message("validation.registry.fba.digits") : null);
    }

    private static string? ValidateMainNonResident(ResidencyType residency, string? passportNumber, string? fbaId)
    {
        if (residency != ResidencyType.NonResident) return null;
        if (string.IsNullOrWhiteSpace(passportNumber)) return BackendMessages.Message("validation.person.passport.required");
        if (string.IsNullOrWhiteSpace(fbaId)) return BackendMessages.Message("validation.person.fba.required");
        if (!System.Text.RegularExpressions.Regex.IsMatch(fbaId.Trim(), @"^[0-9]{1,10}$"))
            return BackendMessages.Message("validation.registry.fba.digits");
        return null;
    }

    private static string? ValidatePersonFields(string? firstName, string? lastName, string? passportNumber) =>
        PersonFieldErrors(firstName, lastName, passportNumber).Select(issue => issue.Message).FirstOrDefault();

    private static IEnumerable<(string Field, string Message)> PersonFieldErrors(
        string? firstName, string? lastName, string? passportNumber)
    {
        const string personNamePattern = @"^[\p{L}][\p{L} '\-]{1,99}$";
        if (string.IsNullOrWhiteSpace(firstName))
            yield return ("firstName", BackendMessages.Message("validation.person.first.name.required"));
        else if (!System.Text.RegularExpressions.Regex.IsMatch(firstName.Trim(), personNamePattern))
            yield return ("firstName", BackendMessages.Message("validation.person.first.name.format"));
        if (string.IsNullOrWhiteSpace(lastName))
            yield return ("lastName", BackendMessages.Message("validation.person.last.name.required"));
        else if (!System.Text.RegularExpressions.Regex.IsMatch(lastName.Trim(), personNamePattern))
            yield return ("lastName", BackendMessages.Message("validation.person.last.name.format"));
        if (!string.IsNullOrWhiteSpace(passportNumber) && InvalidPassport(passportNumber))
            yield return ("passportNumber", BackendMessages.Message("validation.person.passport.format"));
    }

    private static string? ValidateBusinessFields(string? relationBasis, string? specialRelationBasis,
        bool isIdentifiedStaff, long? relatedToPersonId, DateTime? dateFrom, DateTime? dateTo) =>
        BusinessFieldErrors(relationBasis, specialRelationBasis, isIdentifiedStaff, relatedToPersonId, dateFrom, dateTo,
            true, true, true, true).Select(issue => issue.Message).FirstOrDefault();

    private static IEnumerable<(string Field, string Message)> BusinessFieldErrors(string? relationBasis,
        string? specialRelationBasis, bool isIdentifiedStaff, long? relatedToPersonId,
        DateTime? dateFrom, DateTime? dateTo, bool validateStart, bool validateEnd, bool validateStaff, bool validateLink)
    {
        if (relationBasis?.Length > 500)
            yield return ("relationBasis", BackendMessages.Message("validation.person.connection.bounds"));
        if (specialRelationBasis?.Length > 500)
            yield return ("specialRelationBasis", BackendMessages.Message("validation.person.connection.bounds"));
        if (string.IsNullOrWhiteSpace(relationBasis))
            yield return ("relationBasis", BackendMessages.Message("validation.registry.connection.required"));
        if (string.IsNullOrWhiteSpace(specialRelationBasis))
            yield return ("specialRelationBasis", BackendMessages.Message("validation.person.special.basis.required"));
        else if (IsImmediateFamily(specialRelationBasis))
        {
            if (validateLink && !relatedToPersonId.HasValue)
                yield return ("relatedToPersonId", BackendMessages.Message("validation.person.family.link.required"));
        }
        else if (validateStaff && !isIdentifiedStaff)
            yield return ("isIdentifiedStaff", BackendMessages.Message("validation.person.staff.required"));

        if (validateStart && !dateFrom.HasValue)
            yield return ("dateFrom", BackendMessages.Message("validation.registry.start.required"));
        if (validateEnd && !dateTo.HasValue)
            yield return ("dateTo", BackendMessages.Message("validation.person.end.required"));
        if (ValidateDateRange(dateFrom, dateTo) is { } dateError)
            yield return ("dateTo", dateError);
    }

    public static bool IsImmediateFamily(string? value) =>
        string.Equals(value?.Trim(), "UZA_PORODICA", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value?.Trim(), "Član uže porodice povezanog lica", StringComparison.OrdinalIgnoreCase);
}
