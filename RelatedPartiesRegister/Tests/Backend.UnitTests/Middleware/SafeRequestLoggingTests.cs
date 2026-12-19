using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Constants;
using RBBH.ConnectedParties.IoC.Extensions.Logging;
using RBBH.ConnectedParties.IoC.Middleware;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace UnitTests.Middleware;

public sealed class SafeRequestLoggingTests
{
    [Theory]
    [InlineData("GET", "GET")]
    [InlineData("PUT", "PUT")]
    [InlineData("PATCH", "PATCH")]
    [InlineData("DELETE", "DELETE")]
    [InlineData("private-user@example.test", "(other)")]
    [InlineData("GET\r\nforged", "(other)")]
    [InlineData("", "(other)")]
    public void OnlyKnownMethodConstantsAreLogged(string input, string expected) =>
        Assert.Equal(expected, SafeRequestLog.Method(input));

    [Theory]
    [InlineData("051ab9a199c6dc27e402bc02b1881ba2", "051ab9a199c6dc27e402bc02b1881ba2")]
    [InlineData("1393DCC2-95B5-4D38-A78E-02C3AB519BA5", "1393dcc2-95b5-4d38-a78e-02c3ab519ba5")]
    [InlineData("1234-5678-9012-3456", null)]
    [InlineData("private@example.test", null)]
    [InlineData("line\r\nforged", null)]
    public void EnricherNeverEmitsArbitraryRequestHeader(string input, string? expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[AppConstants.CORRELATION_ID] = input;
        var accessor = new HttpContextAccessor { HttpContext = context };
        try
        {
            var sink = new CapturingSink();
            using var logger = new LoggerConfiguration().Enrich.With(new HeaderEnricher(accessor))
                .WriteTo.Sink(sink).CreateLogger();
            logger.Warning("Fixture");
            var entry = Assert.Single(sink.Events);
            if (expected is null)
                Assert.False(entry.Properties.ContainsKey(AppConstants.CORRELATION_ID));
            else
                Assert.Equal(expected, Assert.IsType<ScalarValue>(entry.Properties[AppConstants.CORRELATION_ID]).Value);
            // Logging must not alter the application's correlation transport contract.
            Assert.Equal(input, context.Request.Headers[AppConstants.CORRELATION_ID].ToString());
        }
        finally { accessor.HttpContext = null; }
    }

    [Fact]
    public void MultipleHeaderValuesAreNotLogged()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Append(AppConstants.CORRELATION_ID, new[] { Guid.NewGuid().ToString(), Guid.NewGuid().ToString() });
        Assert.Null(SafeRequestLog.CorrelationId(context));
    }

    [Fact]
    public async Task RequestOutcomeAndExceptionLogsDoNotEchoCustomMethodsOrPrivateValues()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "PRIVATE-METHOD";
        context.Request.Path = "/api/private-user@example.test";
        context.Request.Headers[AppConstants.CORRELATION_ID] = "private-user@example.test";
        context.Response.Body = new MemoryStream();
        var outcomes = new CapturingLogger<RequestOutcomeLoggingMiddleware>();
        await new RequestOutcomeLoggingMiddleware(http =>
        {
            http.Response.StatusCode = StatusCodes.Status400BadRequest;
            return Task.CompletedTask;
        }, outcomes).InvokeAsync(context);

        var errors = new CapturingLogger<GlobalExceptionHandler>();
        await new GlobalExceptionHandler(errors).TryHandleAsync(context,
            new InvalidOperationException("private-user@example.test"), CancellationToken.None);

        foreach (var message in outcomes.Messages.Concat(errors.Messages))
        {
            Assert.Contains("(other)", message);
            Assert.DoesNotContain("PRIVATE-METHOD", message);
            Assert.DoesNotContain("private-user@example.test", message);
        }
        Assert.Single(outcomes.Messages);
        Assert.Single(errors.Messages);
    }

    private sealed class CapturingSink : ILogEventSink
    {
        internal List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        internal List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Assert.Null(exception);
            Messages.Add(formatter(state, exception));
        }
    }
}
