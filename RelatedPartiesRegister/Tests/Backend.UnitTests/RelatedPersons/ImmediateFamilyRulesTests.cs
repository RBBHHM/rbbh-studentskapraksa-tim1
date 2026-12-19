using FluentAssertions;
using RBBH.ConnectedParties.DL.DTO.RelatedPersons;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.Helpers.Validators;
using RBBH.ConnectedParties.Helpers.Policies;

namespace UnitTests.RelatedPersons;

public class ImmediateFamilyRulesTests
{
    [Theory]
    [InlineData("UZA_PORODICA")]
    [InlineData("Član uže porodice povezanog lica")]
    public void IsImmediateFamily_PrepoznajeSifruIIme(string value)
    {
        RelatedPersonValidator.IsImmediateFamily(value).Should().BeTrue();
    }

    [Fact]
    public void Validate_ClanUzePorodiceBezPovezanogLica_VracaJasnuGresku()
    {
        var dto = ValidDto();
        dto.SpecialRelationBasis = "UZA_PORODICA";
        dto.RelatedToPersonId = null;

        RelatedPersonValidator.Validate(dto)
            .Should().Be("validation.person.family.link.required");
    }

    [Fact]
    public void Validate_NezaposlenoLiceKojeNijePorodica_JeOdbijeno()
    {
        var dto = ValidDto();
        dto.IsIdentifiedStaff = false;

        RelatedPersonValidator.Validate(dto).Should().Be("validation.person.staff.required");
    }

    [Fact]
    public void Policy_ClanUzePorodice_PostavljaSveObavezneVrijednosti()
    {
        var dto = ValidDto();
        dto.SpecialRelationBasis = "UZA_PORODICA";
        dto.RelatedToPersonId = Random.Shared.NextInt64(1L << 32, 1L << 50);
        dto.IsIdentifiedStaff = true;
        dto.ConnectedWithBank = false;
        dto.SpecialRelationshipWithBank = true;
        dto.SpecialContract = true;
        dto.MalusClawback = true;
        dto.DeclarationNoFamilyMembers = false;

        ImmediateFamilyPolicy.Apply(dto);

        dto.IsIdentifiedStaff.Should().BeFalse();
        dto.ConnectedWithBank.Should().BeTrue();
        dto.SpecialRelationshipWithBank.Should().BeFalse();
        dto.SpecialContract.Should().BeFalse();
        dto.MalusClawback.Should().BeFalse();
        dto.DeclarationNoFamilyMembers.Should().BeTrue();
        dto.RelatedToPersonId.Should().NotBeNull();
    }

    [Fact]
    public void Policy_DrugiOsnov_UklanjaZaostaluPorodicnuVezu()
    {
        var dto = ValidDto();
        dto.RelatedToPersonId = Random.Shared.NextInt64(1L << 32, 1L << 50);

        ImmediateFamilyPolicy.Apply(dto);

        dto.RelatedToPersonId.Should().BeNull();
    }

    [Fact]
    public void OpenEndedRelationshipIsValidButReversedDatesAreNot()
    {
        var dto = ValidDto();
        dto.DateTo = null;
        RelatedPersonValidator.Validate(dto).Should().BeNull();
        dto.DateTo = dto.DateFrom!.Value.AddDays(-1);
        RelatedPersonValidator.Validate(dto).Should().Be("validation.person.date.order");
    }

    private static CreateRelatedPersonDTO ValidDto() => new()
    {
        FirstName = "Hana",
        LastName = "Mahmutović",
        Residency = ResidencyType.Resident,
        JMBG = "2801984175000",
        RelationBasis = "ZOB-2-V-5",
        SpecialRelationBasis = "UPRAVA",
        IsIdentifiedStaff = true,
        DateFrom = new DateTime(2026, 1, 1),
        DateTo = new DateTime(2027, 1, 1)
    };
}
