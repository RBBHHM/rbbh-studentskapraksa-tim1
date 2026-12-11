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
    [Theory]
    [InlineData("20260930")]
    [InlineData("2026-09-30")]
    [InlineData("30.9.2026.")]
    [InlineData("30.09.2026")]
    [InlineData("2026-09-30 00:00:00.000")]
    public void CoreDateUsesExplicitFormats(string raw) =>
        Assert.Equal(new DateOnly(2026, 9, 30), FinanceMonthlyOptions.ParseCoreDate(raw));

    [Theory]
    [InlineData("")]
    [InlineData("09/10/2026")]
    [InlineData("20260230")]
    [InlineData("2026-09-30 12:00:00")]
    public void InvalidOrAmbiguousDatesBlockGeneration(string raw) =>
        Assert.Throws<BusinessRuleException>(() => FinanceMonthlyOptions.ParseCoreDate(raw));

    [Fact]
    public void RegisterCatalogMatchesTheDecemberExtractAndFlagsOnlySharedLeaves()
    {
        (string Filter, string Header, string Leaves)[] fixture = [
            ("Loans", "Krediti", "1020100,1020101,1020102,1020108"),
            ("Accruals", "AVR_PVR_Krediti", "1020104,1020105"),
            ("Modification", "Efekti_Modifikacija", "1020106"),
            ("FairValue", "IV_FV", "1020110,1020204"),
            ("CashAndMR", "Gotovina_gotovinski_ekvivalenti_OR", "1010100,1010200,1010202,1010204,1010300,1010400,1010207"),
            ("Bond", "Vrijednosni_papiri", "1030101"),
            ("InterestsFees", "Kamate_Naknade", "1010206,1010302,1020200,1020201,1020300,1030200,1020202"),
            ("EquityInstruments", "Ulaganja_FV", "1040100,1040101,1040200,1040201"),
            ("OtherFinancialAsset", "Ostala_finansijska_imovina", "1020400"),
            ("CurrentTax", "Unaprijed_placeni_porez_na_dobit", "1080100,2070100"),
            ("DeferredTax", "Odgodjena_poreska_imovina", "1080101"),
            ("FixedAsset", "Stalna_Sredstva", "1090100,1090101,1090102,1090200,1090201,1090300,1090301,1090302,1100200,1100201,1100202"),
            ("Investments", "Ulaganja_u_zavisna_drustva", "1120101,1120103"),
            ("OtherNon-FinancialAsset", "Ostala_nefinansijska_imovina", "1120100,1120101,1120102,1120103,1110100"),
            ("ECL - BS", "Bilans_IV", "1010201,1010203,1010205,1010301,1010304,1020109,1020103,1020203,1020301,1020401,1030102,1030203"),
            ("OtherContigentLiabilities", "VB_Potencijalne_obaveze", "4010100,4010101,4010104,4010109"),
            ("ECL - VB", "VB_IV", "2080100"),
            ("UnusedLimits", "VB_Neiskoristeni_limiti", "4010103,4010105,4010106")
        ];
        var settings = new FinanceMonthlyOptions { FilterColumns = fixture.ToDictionary(x => x.Filter, x => x.Header) };
        var rows = fixture.SelectMany(x => x.Leaves.Split(',').Select(c => (x.Filter, c)));
        var metrics = ReportService.ResolveMetrics(rows, settings, NullLogger.Instance);
        Assert.Equal(18, metrics.Count(x => x.Codes.Length > 0));
        Assert.Contains("'1010207'", metrics[4].Codes);
        Assert.DoesNotContain("'1110100'", metrics[12].Codes);
        Assert.Contains("'1110100'", metrics[14].Codes);
        Assert.Equal("Finrep_Bs IN ('1120101','1120103')", ReportService.OverlapCondition(metrics, "Finrep_Bs"));
        Assert.Equal("1 = 0", ReportService.OverlapCondition(
            ReportService.ResolveMetrics(Sample.Select(c => (c, c)), new(), NullLogger.Instance), "Finrep_Bs"));
    }
}
