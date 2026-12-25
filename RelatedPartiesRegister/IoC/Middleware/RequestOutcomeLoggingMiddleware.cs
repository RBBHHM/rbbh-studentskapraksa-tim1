using System.Diagnostics;
using Microsoft.AspNetCore.Routing;
using RBBH.ConnectedParties.IoC.Extensions.Logging;

namespace RBBH.ConnectedParties.IoC.Middleware;

/// <summary>Records API outcomes without identifiers, claims, tokens or query strings.</summary>
public sealed class RequestOutcomeLoggingMiddleware(RequestDelegate next, ILogger<RequestOutcomeLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var started = Stopwatch.GetTimestamp();
        await next(context);

        var status = context.Response.StatusCode;
        if (status < 400)
            return;

        // Route templates retain the operation name without concrete path identifiers.
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(unmatched)";
        if (status == StatusCodes.Status499ClientClosedRequest && context.RequestAborted.IsCancellationRequested)
        {
            var elapsed = Stopwatch.GetElapsedTime(started);
            logger.Log(elapsed.TotalSeconds >= 5 ? LogLevel.Warning : LogLevel.Debug,
                "Caller cancelled request. Method {RequestMethod}. Route {Route}. Phase {Phase}. ElapsedMs {ElapsedMs}. TraceId {TraceId}. RequestId {RequestId}",
                SafeRequestLog.Method(context.Request.Method), route, context.Items["FinancePhase"] ?? "Request", elapsed.TotalMilliseconds,
                Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier, context.TraceIdentifier);
            return;
        }
        var code = status switch
        {
            StatusCodes.Status401Unauthorized => "authentication.required",
            StatusCodes.Status403Forbidden => "authorization.forbidden",
            StatusCodes.Status404NotFound => "request.not_found",
            StatusCodes.Status409Conflict => "request.conflict",
            StatusCodes.Status429TooManyRequests => "request.rate_limited",
            _ => "http." + status
        };
        if (context.Items["ReportFailureCode"] is string reportCode)
        {
            logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Warning,
                "Report request rejected. Kind {Kind}. Period {Period}. Status {StatusCode}. FailureCode {FailureCode}. ElapsedMs {ElapsedMs}. TraceId {TraceId}. RequestId {RequestId}",
                context.Items["ReportKind"], context.Items["ReportPeriod"], status, reportCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier,
                context.TraceIdentifier);
            return;
        }
        logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Warning,
            "API request rejected. Method {RequestMethod}. Route {Route}. Status {StatusCode}. FailureCode {FailureCode}. ElapsedMs {ElapsedMs}. TraceId {TraceId}. RequestId {RequestId}. CorrelationId {CorrelationId}",
            SafeRequestLog.Method(context.Request.Method), route, status, code, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            Activity.Current?.TraceId.ToString(), context.TraceIdentifier,
            SafeRequestLog.CorrelationId(context));
    }
}
