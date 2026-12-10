using RBBH.ConnectedParties.Helpers.Constants;
using RBBH.ConnectedParties.Exceptions;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace UnitTests.Middleware
{

    public class GlobalExceptionHandlerTests
    {
        [Fact]
        public void SafeFailureDetailsKeepBusinessAndDependencyCodesWithoutMessages()
        {
            var rule = SafeFailureDiagnostics.From(new BusinessRuleException(503, "release_notes.unavailable"));
            Assert.Equal("release_notes.unavailable", rule.Code);
            var upstream = SafeFailureDiagnostics.From(
                new HttpRequestException("private-response-data", null, HttpStatusCode.BadGateway));
            Assert.Equal("http.502", upstream.Code);
            Assert.Equal(HttpStatusCode.BadGateway, upstream.UpstreamStatus);
            Assert.DoesNotContain("private-response-data", upstream.ToString());
        }

        [Fact]
        public async Task TryHandleAsync_LogsErrorAndSetsStatusCode_WhenExceptionOccurs()
        {
            // Arrange
            var logger = Substitute.For<ILogger<GlobalExceptionHandler>>();
            var handler = new GlobalExceptionHandler(logger);

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Method = "GET";
            httpContext.Request.Path = "/test";
            httpContext.Request.Headers[AppConstants.CORRELATION_ID] = "test-correlation-id";

            var exception = new ApplicationException("Test exception");

            // Act
            var result = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

            // Assert
            Assert.True(result); // Handler je zapisao siguran ProblemDetails odgovor.
            Assert.Equal(StatusCodes.Status400BadRequest, httpContext.Response.StatusCode); // Check the status code
        }

        [Fact]
        public async Task TryHandleAsync_HandlesNonApplicationException()
        {
            // Arrange
            var logger = Substitute.For<ILogger<GlobalExceptionHandler>>();
            var handler = new GlobalExceptionHandler(logger);

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Method = "GET";
            httpContext.Request.Path = "/test";
            httpContext.Request.Headers[AppConstants.CORRELATION_ID] = "test-correlation-id";

            var exception = new Exception("General exception"); // Non-ApplicationException

            // Act
            var result = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);

            // Assert
            Assert.True(result); // Handler je zapisao siguran ProblemDetails odgovor.
            Assert.Equal(StatusCodes.Status500InternalServerError, httpContext.Response.StatusCode); // Check the status code
        }
    }
}
