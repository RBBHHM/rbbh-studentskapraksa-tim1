using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.IoC.Extensions.Logging;

/// <summary>Only known HTTP method constants and canonical correlation identifiers enter operational logs.</summary>
internal static class SafeRequestLog
{
    // HTTP permits custom method tokens; never log the raw caller-provided token.
    internal static string Method(string? value) => value switch
    {
        "GET" => "GET",
        "HEAD" => "HEAD",
        "POST" => "POST",
        "PUT" => "PUT",
        "PATCH" => "PATCH",
        "DELETE" => "DELETE",
        "OPTIONS" => "OPTIONS",
        "TRACE" => "TRACE",
        "CONNECT" => "CONNECT",
        _ => "(other)"
    };

    // Keep the correlation transport contract intact. Only the standard GUID
    // and W3C trace-id representations are safe to include in operational logs.
    // In particular, arbitrary legacy alphanumeric identifiers may contain PII.
    internal static string? CorrelationId(HttpContext? context)
    {
        if (context is null) return null;
        var values = context.Request.Headers[AppConstants.CORRELATION_ID];
        if (values.Count != 1) return null;
        var value = values[0];
        if (value is { Length: 32 } && Guid.TryParseExact(value, "N", out var trace))
            return trace.ToString("N");
        if (value is { Length: 36 } && Guid.TryParseExact(value, "D", out var guid))
            return guid.ToString("D");
        return null;
    }
}
