using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Exceptions;

namespace UnitTests.Services.LargeExposureServiceTests;

public sealed class LargeExposureCalculationTests
{
    private static readonly DateTime Date = new(2026, 9, 30);
    [Theory]
    [InlineData(999.999, false)]
    [InlineData(1000, false)]
    [InlineData(1000.001, true)]
    public void ThresholdUsesUnroundedNetNotGross(double net, bool expected)
    {
        var row = new FinrepExposure("001", "Example", null, 5000m, 4000m, (decimal)net);
        var result = LargeExposureService.CalculateRows(Date, 10000m, [new("001", null)], [row])["001"];
        Assert.Equal(expected, result.IndividualLarge);
        Assert.Equal(expected, result.IsLargeExposure);
        Assert.Equal((decimal)net / 10000m * 100m, result.Percentage);
        Assert.Null(result.GroupPercentage);
    }

    [Fact]
    public void GccIncludesMembersOutsideRegistryAndCalculatesTheirShare()
    {
        FinrepExposure[] rows = [new("001", "Registered", "99", 700m, 100m, 600m),
            new("002", "Outside registry", "99", 650m, 50m, 600m)];
        var result = LargeExposureService.CalculateRows(Date, 10000m, [new("001", "99")], rows)["001"];
        Assert.False(result.IndividualLarge);
        Assert.True(result.GroupLarge);
        Assert.True(result.IsLargeExposure);
        Assert.Equal(1200m, result.GroupNetExposure);
        Assert.Equal(12m, result.GroupPercentage);
        Assert.Equal(50m, result.MemberShare);
    }

    [Fact]
    public void MissingOrConflictingGccDoesNotBecomeFalse()
    {
        var rows = new[] { new FinrepExposure("001", "Example", "99", 0m, 0m, 0m) };
        Assert.Empty(LargeExposureService.CalculateRows(Date, 10000m, [new("001", "88"), new("002", null)], rows));
    }

    [Fact]
    public void ZeroGroupHasNoMemberShare()
    {
        var result = LargeExposureService.CalculateRows(Date, 10000m, [new("001", "99")],
            [new("001", "Example", "99", 0m, 0m, 0m)])["001"];
        Assert.Null(result.MemberShare); Assert.False(result.IsLargeExposure);
    }

    [Fact]
    public void InvalidCapitalOrDuplicateCustomerCannotProduceCalculation()
    {
        var row = new FinrepExposure("001", "Example", null, 10m, 0m, 10m);
        Assert.Throws<BusinessRuleException>(() => LargeExposureService.CalculateRows(Date, 0, [new("001", null)], [row]));
        Assert.Throws<BusinessRuleException>(() => LargeExposureService.CalculateRows(Date, 100m, [new("001", null)], [row, row]));
    }
}
