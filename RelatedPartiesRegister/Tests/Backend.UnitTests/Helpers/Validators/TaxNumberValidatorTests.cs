using FluentAssertions;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Validators;

namespace UnitTests.Helpers.Validators
{
    public class TaxNumberValidatorTests
    {
        // Isti algoritam kontrolne cifre kao JMBG -> "1111111111111" je validan.
        private const string ValidTaxNumber = "1111111111111";

        [Theory]
        [InlineData(ValidTaxNumber)]
        [InlineData("1234567890125")]
        public void ValidateTaxNumber_WithValidNumber_ReturnsTrue(string taxNumber)
        {
            // Act
            var result = TaxNumberValidator.ValidateTaxNumber(taxNumber);

            // Assert
            result.Should().BeTrue();
        }

        [Fact]
        public void ValidateTaxNumber_WithSurroundingWhitespace_TrimsAndReturnsTrue()
        {
            // Act
            var result = TaxNumberValidator.ValidateTaxNumber($"  {ValidTaxNumber}  ");

            // Assert
            result.Should().BeTrue();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ValidateTaxNumber_WithEmptyOrWhitespace_ThrowsValidationException(string? taxNumber)
        {
            // Act
            var act = () => TaxNumberValidator.ValidateTaxNumber(taxNumber!);

            // Assert
            act.Should().Throw<ValidationException>()
                .Which.Field.Should().Be("PoreaskiBroj");
        }

        [Theory]
        [InlineData("123")]
        [InlineData("12345678901234")]
        [InlineData("11111111111x1")]
        [InlineData("١١١١١١١١١١١١١")]
        public void ValidateTaxNumber_WithInvalidFormat_ThrowsValidationException(string taxNumber)
        {
            // Act
            var act = () => TaxNumberValidator.ValidateTaxNumber(taxNumber);

            // Assert
            act.Should().Throw<ValidationException>()
                .Which.ErrorMessage.Should().Be("validation.tax.format");
        }

        [Theory]
        [InlineData("1111111111110")]
        [InlineData("1234567890123")]
        public void ValidateTaxNumber_WithInvalidControlDigit_ThrowsValidationException(string taxNumber)
        {
            // Act
            var act = () => TaxNumberValidator.ValidateTaxNumber(taxNumber);

            // Assert
            act.Should().Throw<ValidationException>()
                .Which.ErrorMessage.Should().Be("validation.tax.checksum");
        }
    }
}
