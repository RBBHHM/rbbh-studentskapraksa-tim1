using System.ComponentModel;
using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Data.SqlClient;

namespace RBBH.ConnectedParties.BL.Services;

internal sealed class FinanceSqlConfigurationException(string reason) : InvalidOperationException("Finance SQL connection configuration is invalid.")
{
    internal string Reason { get; } = reason;
}

internal sealed record FinanceSqlFailure(string Category, string? ConfigurationReason, string SqlNumbers,
    SocketError? SocketCode, int? NativeCode, string ExceptionTypes);

internal static class FinanceSqlDiagnostics
{
    internal static FinanceSqlFailure Describe(Exception error)
    {
        var chain = new List<Exception>();
        for (Exception? current = error; current is not null; current = current.InnerException)
            chain.Add(current);

        var configuration = chain.OfType<FinanceSqlConfigurationException>().FirstOrDefault();
        var numbers = chain.OfType<SqlException>().SelectMany(sql => sql.Errors.Cast<SqlError>())
            .Select(item => item.Number).Distinct().ToArray();
        var socket = chain.OfType<SocketException>().FirstOrDefault()?.SocketErrorCode;
        var native = chain.OfType<Win32Exception>().FirstOrDefault()?.NativeErrorCode;

        var category = configuration is not null ? "Configuration"
            : numbers.Any(number => number is 18452 or 18456 or 18470 or 18487 or 18488) ? "SqlLoginRejected"
            : numbers.Any(number => number is 4060 or 916) ? "DatabaseUnavailableOrDenied"
            : chain.Any(item => item is AuthenticationException) ? "SecurityHandshake"
            : chain.Any(item => item is DllNotFoundException or EntryPointNotFoundException) ? "NativeDependency"
            : socket is SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData ? "Dns"
            : socket == SocketError.TimedOut || numbers.Contains(-2) || chain.Any(item => item is TimeoutException) ? "Timeout"
            : socket is not null ? "Network"
            : "Unclassified";

        // Never inspect or log exception messages, data, stack traces, connection strings or credentials.
        return new(category, configuration?.Reason, string.Join(",", numbers), socket, native,
            string.Join(">", chain.Select(item => item.GetType().Name)));
    }

    internal static void LogOpenFailure(ILogger logger, string operation, Exception error)
    {
        var failure = Describe(error);
        logger.LogWarning("Finance SQL connection failed. Operation {Operation}. Category {Category}. ConfigurationReason {ConfigurationReason}. SqlNumbers {SqlNumbers}. SocketCode {SocketCode}. NativeCode {NativeCode}. ExceptionTypes {ExceptionTypes}. TraceId {TraceId}",
            operation, failure.Category, failure.ConfigurationReason, failure.SqlNumbers, failure.SocketCode,
            failure.NativeCode, failure.ExceptionTypes, System.Diagnostics.Activity.Current?.TraceId.ToString());
    }
}
