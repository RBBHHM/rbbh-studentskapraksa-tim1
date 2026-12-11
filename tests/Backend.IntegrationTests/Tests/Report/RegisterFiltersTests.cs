using Microsoft.Extensions.Logging.Abstractions;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Exceptions;

namespace IntegrationTests.Tests.Report;

public sealed class RegisterFiltersTests
{
    private static readonly string[] Sample = [
        "1020100", "1020105", "1020106", "1020110", "1010100", "1030100", "1020200", "1040100",
        "1020400", "1080100", "1080101", "1090100", "1070300", "1120100", "1010201",
        "4010100", "4010103", "2080100"
    ];

    [Fact]
    public void CatalogControlsTheActiveCodesWithoutMultiplyingAmounts()
    {
        var settings = new FinanceMonthlyOptions { FilterColumns = new() { ["Bond"] = "Vrijednosni_papiri" } };
        var rows = Sample.Select(code => (code, code)).Append(("Bond", "1030199")).Append(("Bond", "1030199"));
        var metrics = ReportService.ResolveMetrics(rows, settings, NullLogger.Instance);
        Assert.Equal("'1030100','1030199'", metrics[5].Codes);
        var codes = SqlFinanceMonthlySource.ExposureCodes(metrics);
        Assert.Contains("'1030199'", codes.Balance);
        Assert.DoesNotContain("1040100", codes.Balance);
        Assert.DoesNotContain("1020101", codes.Balance);
        Assert.Equal("'4010100','4010103'", codes.OffBalance);
    }

    [Theory]
    [InlineData("1' OR 1=1")]
    [InlineData("9999999")]
    [InlineData("1020100")]
    public void InvalidUnknownAndConflictingCatalogRowsStopGeneration(string leaf)
    {
        var settings = new FinanceMonthlyOptions { FilterColumns = new() { ["Bond"] = "Vrijednosni_papiri" } };
        var rows = Sample.Select(code => (code, code)).Append((leaf == "9999999" ? "Unknown" : "Bond", leaf));
        Assert.Throws<BusinessRuleException>(() => ReportService.ResolveMetrics(rows, settings, NullLogger.Instance));
    }

    [Fact]
    public void MissingComponentDoesNotBecomeZero()
    {
        Assert.Throws<BusinessRuleException>(() => ReportService.ResolveMetrics(
            Sample.Skip(1).Select(code => (code, code)), new(), NullLogger.Instance));
    }
}
