using System.Net;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace RBBH.ConnectedParties.Exceptions;

public sealed record SafeFailureDiagnostics(string Type, string Code, string Source,
    int? SqlNumber, HttpStatusCode? UpstreamStatus)
{
    public static SafeFailureDiagnostics From(Exception exception)
    {
        var sql = exception as SqlException ?? (exception as DbUpdateException)?.InnerException as SqlException;
        var http = exception as HttpRequestException;
        var code = exception is BusinessRuleException business
            ? business.Code
            : sql is not null ? $"sql.{sql.Number}"
            : http?.StatusCode is { } status ? $"http.{(int)status}"
            : "unexpected_error";
        var method = exception.TargetSite;
        var source = method is null ? "(not available)" : $"{method.DeclaringType?.FullName}.{method.Name}";
        return new(exception.GetType().Name, code, source, sql?.Number, http?.StatusCode);
    }
}
