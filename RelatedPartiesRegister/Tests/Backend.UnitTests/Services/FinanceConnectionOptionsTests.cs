using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using RBBH.ConnectedParties.BL.Services;

namespace UnitTests.Services;

public class FinanceConnectionOptionsTests
{
    // Synthetic fixture credentials only.
    private const string SqlLogin = "Server=finance;Database=FinRep;User ID=fixture;Password=fixture-only;";

    [Theory]
    [InlineData("Integrated Security=True;Encrypt=False;TrustServerCertificate=False", null, "FinRep")]
    [InlineData("Trusted_Connection=SSPI;Encrypt=True;TrustServerCertificate=False", "DailyFinance", "DailyFinance")]
    [InlineData("Authentication=Sql Password;Encrypt=Strict;TrustServerCertificate=False", "Defaults", "Defaults")]
    [InlineData("Integrated Security=False;Persist Security Info=True", null, "FinRep")]
    [InlineData("", null, "FinRep")]
    public void FinanceConnectionsUseSqlLoginAndPreserveExistingEncryptionPolicy(
        string securityOptions, string? database, string expectedDatabase)
    {
        var settings = new FinanceMonthlyOptions { ConnectionString = SqlLogin + securityOptions };

        var connection = settings.ConnectionOptions(database);

        Assert.Equal(SqlConnectionEncryptOption.Mandatory, connection.Encrypt);
        Assert.True(connection.TrustServerCertificate);
        Assert.Equal("finance", connection.DataSource);
        Assert.Equal(expectedDatabase, connection.InitialCatalog);
        Assert.False(connection.IntegratedSecurity);
        Assert.False(connection.PersistSecurityInfo);
        Assert.Equal("fixture", connection.UserID);
        Assert.Equal("fixture-only", connection.Password);
        Assert.Equal(5, connection.ConnectTimeout);
    }

    [Theory]
    [InlineData("Server=finance;Integrated Security=True", "MissingSqlCredentials")]
    [InlineData("Server=finance;User ID=fixture", "MissingSqlCredentials")]
    [InlineData("Server=finance;Password=fixture-only", "MissingSqlCredentials")]
    [InlineData("Server=finance;Authentication=Active Directory Integrated", "UnsupportedAuthentication")]
    [InlineData("User ID=fixture;Password=fixture-only", "MissingDataSource")]
    [InlineData("not a connection string", "InvalidConnectionString")]
    public void InvalidFinanceConfigurationFailsBeforeConnecting(string connectionString, string reason)
    {
        var settings = new FinanceMonthlyOptions { ConnectionString = connectionString };
        var error = Assert.Throws<FinanceSqlConfigurationException>(() => settings.ConnectionOptions());
        Assert.Equal(reason, error.Reason);
    }

    [Theory]
    [InlineData("PeriodDiscovery")]
    [InlineData("DailyCalendar")]
    [InlineData("DailyFinRep")]
    [InlineData("MonthlyFinRep")]
    [InlineData("MonthlyExposure")]
    [InlineData("FbaDpd")]
    public async Task OpenConnectionRejectsMissingCredentialsWithSafeDiagnostic(string operation)
    {
        var settings = new FinanceMonthlyOptions { ConnectionString = "Server=sensitive-host;User ID=sensitive-user;Integrated Security=True" };
        var logger = new CapturingLogger();

        await Assert.ThrowsAsync<FinanceSqlConfigurationException>(() => settings.OpenConnectionAsync(logger, operation, default));

        Assert.Contains(operation, logger.Message);
        Assert.Contains("MissingSqlCredentials", logger.Message);
        Assert.DoesNotContain("sensitive-host", logger.Message);
        Assert.DoesNotContain("sensitive-user", logger.Message);
        Assert.Null(logger.Exception);
    }

    [Fact]
    public async Task CancelledConnectionDoesNotLogSourceFailure()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var logger = new CapturingLogger();
        var settings = new FinanceMonthlyOptions { ConnectionString = SqlLogin };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => settings.OpenConnectionAsync(logger, "PeriodDiscovery", cancellation.Token));
        Assert.Empty(logger.Message);
    }

    [Theory]
    [InlineData(SocketError.HostNotFound, "Dns")]
    [InlineData(SocketError.ConnectionRefused, "Network")]
    [InlineData(SocketError.TimedOut, "Timeout")]
    public void ConnectionDiagnosticClassifiesNestedSocketErrors(SocketError socketCode, string category)
    {
        var failure = FinanceSqlDiagnostics.Describe(new InvalidOperationException("sensitive-host",
            new SocketException((int)socketCode)));
        Assert.Equal(category, failure.Category);
        Assert.Equal((SocketError?)socketCode, failure.SocketCode);
        Assert.DoesNotContain("sensitive-host", failure.ToString());
    }

    [Fact]
    public void ConnectionDiagnosticDoesNotLogExceptionMessagesOrObjects()
    {
        var logger = new CapturingLogger();
        FinanceSqlDiagnostics.LogOpenFailure(logger, "DailyCalendar",
            new InvalidOperationException("sensitive-user", new AuthenticationException("sensitive-password")));
        Assert.Contains("SecurityHandshake", logger.Message);
        Assert.DoesNotContain("sensitive-user", logger.Message);
        Assert.DoesNotContain("sensitive-password", logger.Message);
        Assert.Null(logger.Exception);
    }

    private sealed class CapturingLogger : ILogger
    {
        internal string Message { get; private set; } = "";
        internal Exception? Exception { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Message = formatter(state, exception);
            Exception = exception;
        }
    }
}
