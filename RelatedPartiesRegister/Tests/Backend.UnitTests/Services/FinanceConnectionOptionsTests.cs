using Microsoft.Data.SqlClient;
using RBBH.ConnectedParties.BL.Services;

namespace UnitTests.Services;

public class FinanceConnectionOptionsTests
{
    [Theory]
    [InlineData("Encrypt=False;TrustServerCertificate=False", null, "FinRep")]
    [InlineData("Encrypt=True;TrustServerCertificate=False", "DailyFinance", "DailyFinance")]
    [InlineData("Encrypt=Strict;TrustServerCertificate=False", "Defaults", "Defaults")]
    [InlineData("", null, "FinRep")]
    public void FinanceConnectionsAlwaysUseEncryptedTrustedServerPolicy(
        string securityOptions, string? database, string expectedDatabase)
    {
        var settings = new FinanceMonthlyOptions
        {
            ConnectionString = $"Server=finance;Database=FinRep;Integrated Security=True;{securityOptions}"
        };

        var connection = settings.ConnectionOptions(database);

        Assert.Equal(SqlConnectionEncryptOption.Mandatory, connection.Encrypt);
        Assert.True(connection.TrustServerCertificate);
        Assert.Equal("finance", connection.DataSource);
        Assert.Equal(expectedDatabase, connection.InitialCatalog);
        Assert.True(connection.IntegratedSecurity);
        Assert.Equal(5, connection.ConnectTimeout);
    }
}
