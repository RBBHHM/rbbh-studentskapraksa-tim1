using RBBH.ConnectedParties.Exceptions.Helpers;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using RBBH.ConnectedParties.IoC.Extensions.Logging;

namespace RBBH.ConnectedParties.Exceptions
{
    public sealed class GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            int statusCode = ExceptionToStatusCodeHelper.GetStatus(exception);
            httpContext.Response.StatusCode = statusCode;

            var route = ((httpContext.GetEndpoint() ?? httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint)
                as RouteEndpoint)?.RoutePattern.RawText ?? "(unmatched)";
            var failure = SafeFailureDiagnostics.From(exception);
            logger.Log(statusCode >= 500 ? LogLevel.Error : LogLevel.Warning,
                "API operation failed. Method {RequestMethod}. Route {Route}. Status {StatusCode}. FailureCode {FailureCode}. FailureType {FailureType}. FailureSource {FailureSource}. SqlNumber {SqlNumber}. UpstreamStatus {UpstreamStatus}. TraceId {TraceId}",
                SafeRequestLog.Method(httpContext.Request.Method),
                route,
                statusCode,
                failure.Code,
                failure.Type,
                failure.Source,
                failure.SqlNumber,
                failure.UpstreamStatus,
                httpContext.TraceIdentifier);

            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = statusCode >= 500 ? RBBH.ConnectedParties.Localization.BackendMessages.Text("request.unavailable.title") : RBBH.ConnectedParties.Localization.BackendMessages.Text("request.invalid.title"),
                Detail = statusCode >= 500
                    ? RBBH.ConnectedParties.Localization.BackendMessages.Text("request.unavailable.detail")
                    : RBBH.ConnectedParties.Localization.BackendMessages.Text("request.invalid.detail"),
                Instance = $"{SafeRequestLog.Method(httpContext.Request.Method)} {route}"
            };
            problem.Extensions["traceId"] = httpContext.TraceIdentifier;
            if (exception is BusinessRuleException business)
            {
                problem.Extensions["code"] = business.Code;
                problem.Detail = business.Message;
            }
            else if (exception is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
                problem.Extensions["code"] = "request.concurrent_change";
            if (exception is ValidationException { Field: { Length: > 0 } field })
            {
                // Business messages can interpolate identifiers. Publish the field,
                // not raw exception text or submitted personal/business data.
                problem.Extensions["errors"] = new Dictionary<string, string[]>
                {
                    [field] = [RBBH.ConnectedParties.Localization.BackendMessages.Text("request.invalid.detail")]
                };
            }
            // Resolve per request: the exception handler is singleton, while the catalog/database is scoped.
            var catalog = httpContext.RequestServices?.GetService<BL.Services.RuntimeLocalizationCatalog>();
            if (catalog is not null)
            {
                try
                {
                    var language = httpContext.Request.Headers.AcceptLanguage.ToString();
                    var family = statusCode >= 500 ? "unavailable" : "invalid";
                    var titleKey = $"errors.request.{family}.title";
                    var detailKey = $"errors.request.{family}.detail";
                    var rule = exception as BusinessRuleException;
                    var resourceKey = rule is null ? null : "errors." + rule.Code.Replace('_', '.');
                    if (resourceKey is not null) problem.Extensions["resourceKey"] = resourceKey;
                    var pack = await catalog.ForRequest(language, cancellationToken);
                    if (rule is not null && resourceKey is not null)
                    {
                        var translated = catalog.Text(resourceKey, pack);
                        if (translated != resourceKey)
                        {
                            try { problem.Detail = string.Format(System.Globalization.CultureInfo.InvariantCulture, translated, rule.Parameters.ToArray()); }
                            catch (FormatException)
                            {
                                if (pack is not null && pack.Language != pack.FallbackLanguage)
                                {
                                    var fallback = await catalog.Resources(pack.FallbackLanguage, cancellationToken);
                                    var baseline = catalog.Text(resourceKey, fallback);
                                    try { problem.Detail = string.Format(System.Globalization.CultureInfo.InvariantCulture, baseline, rule.Parameters.ToArray()); }
                                    catch (FormatException) { problem.Detail = resourceKey; }
                                }
                                else problem.Detail = resourceKey;
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(language) && !language.StartsWith("BS", StringComparison.OrdinalIgnoreCase))
                        {
                            var genericDetail = catalog.Text(detailKey, pack);
                            if (genericDetail != detailKey) problem.Detail = genericDetail;
                        }
                    }
                    else
                    {
                        var detail = catalog.Text(detailKey, pack);
                        if (detail != detailKey) problem.Detail = detail;
                    }
                    var title = catalog.Text(titleKey, pack);
                    if (title != titleKey) problem.Title = title;
                    if (exception is ValidationException { Field: { Length: > 0 } validationField })
                        problem.Extensions["errors"] = new Dictionary<string, string[]>
                        {
                            [validationField] = [catalog.Text(detailKey, pack)]
                        };
                }
                catch (Exception localizationFailure) when (localizationFailure is not OperationCanceledException)
                {
                    // A broken/missing catalog must never hide the original safe failure or leak storage details.
                    var localization = SafeFailureDiagnostics.From(localizationFailure);
                    logger.LogWarning(
                        "Error localization failed. FailureCode {FailureCode}. FailureType {FailureType}. FailureSource {FailureSource}. SqlNumber {SqlNumber}. TraceId {TraceId}",
                        localization.Code, localization.Type, localization.Source, localization.SqlNumber, httpContext.TraceIdentifier);
                }
            }
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            return true;
        }

    }

}
