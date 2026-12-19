using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RBI.ApiCore;
using RBBH.RelatedPartiesRegister.Web.Api;

namespace Web.Blazor.Tests;

public sealed class ReleaseNotesApiTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(respond(request));
    }

    private static ServiceProvider Client(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddRbiApiClient<IReleaseNotesApi, ReleaseNotesApi>("ReleaseNotes",
            options => options.BaseUrl = new("https://api.example.test/"))
            .ConfigurePrimaryHttpMessageHandler(() => new Handler(respond));
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("uat")]
    [InlineData("prod")]
    public async Task ReadsOnlyTheSelectedReleaseEnvironment(string environment)
    {
        string? requestPath = null;
        await using var provider = Client(request =>
        {
            requestPath = request.RequestUri!.PathAndQuery;
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"items\":[{\"tag\":\"v1.0.0\",\"title\":\"Test\",\"body\":\"Notes\",\"publishedAt\":null,\"url\":\"\",\"environment\":\"prod\"}]}", Encoding.UTF8, "application/json")
            };
        });
        var entries = await provider.GetRequiredService<IReleaseNotesApi>().ListAsync(environment);
        Assert.Single(entries.Items);
        Assert.Equal($"/api/release-notes?environment={environment}", requestPath);
    }

    [Fact]
    public async Task UnavailableGitHubNeverInventsReleaseHistory()
    {
        await using var provider = Client(_ => new(HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<RegistryApiException>(() => provider.GetRequiredService<IReleaseNotesApi>().ListAsync());
    }

    [Theory]
    [InlineData("uat", 1)]
    [InlineData("prod", 21)]
    public async Task TrackedListPassesEnvironmentAndPageAndPreservesHasNext(string environment, int page)
    {
        await using var provider = Client(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"/api/release-notes/tracked?environment={environment}&page={page}", request.RequestUri!.PathAndQuery);
            return Json(HttpStatusCode.OK, """{"items":[],"hasNext":true}""");
        });
        Assert.True((await provider.GetRequiredService<IReleaseNotesApi>().TrackedAsync(environment, page)).HasNext);
    }

    [Theory]
    [InlineData(false, "/api/release-notes/tracked/42")]
    [InlineData(true, "/api/release-notes/tracked/uat/v1.2.3")]
    public async Task DetailsRequestsPreserveCommitMessages(bool byVersion, string path)
    {
        await using var provider = Client(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(path, request.RequestUri!.AbsolutePath);
            return Json(HttpStatusCode.OK,
                """{"id":42,"head":"sha","comment":"Original","modifiedAt":null,"commits":[{"sha":"sha","message":"Subject\n\nBody"}]}""");
        });
        var api = provider.GetRequiredService<IReleaseNotesApi>();
        var result = byVersion ? await api.FindAsync("uat", "v1.2.3") : await api.DetailsAsync(42);
        Assert.Equal("Subject\n\nBody", Assert.Single(result.Commits).Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "denied")]
    [InlineData(HttpStatusCode.Conflict, "request.concurrent_change")]
    [InlineData(HttpStatusCode.NotFound, "gateway.not_found")]
    [InlineData(HttpStatusCode.MethodNotAllowed, "gateway.method_not_allowed")]
    public async Task EditSendsExpectedRevisionAndPreservesStructuredErrors(HttpStatusCode status, string code)
    {
        var revision = new DateTimeOffset(2026, 11, 28, 20, 0, 0, TimeSpan.Zero);
        await using var provider = Client(request =>
        {
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("/api/release-notes/tracked/42", request.RequestUri!.AbsolutePath);
            using var json = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal("Nova napomena", json.RootElement.GetProperty("comment").GetString());
            Assert.Equal(revision, json.RootElement.GetProperty("expectedModifiedAt").GetDateTimeOffset());
            return Json(status, JsonSerializer.Serialize(new { code }), "application/problem+json");
        });
        var error = await Assert.ThrowsAsync<RegistryApiException>(() =>
            provider.GetRequiredService<IReleaseNotesApi>().SaveAsync(42, "Nova napomena", revision));
        Assert.Equal(status, error.StatusCode);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task InitialCommentWithNoPreviousRevisionUsesExistingPutRoute()
    {
        await using var provider = Client(request =>
        {
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("/api/release-notes/tracked/42", request.RequestUri!.AbsolutePath);
            using var json = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal("Initial comment", json.RootElement.GetProperty("comment").GetString());
            Assert.True(!json.RootElement.TryGetProperty("expectedModifiedAt", out var revision) ||
                        revision.ValueKind == JsonValueKind.Null);
            return Json(HttpStatusCode.OK, """{"id":42,"head":"sha","comment":"Initial comment","modifiedAt":"2026-12-19T20:00:00Z","commits":[]}""");
        });
        var saved = await provider.GetRequiredService<IReleaseNotesApi>().SaveAsync(42, "Initial comment", null);
        Assert.Equal("Initial comment", saved.Comment);
        Assert.NotNull(saved.ModifiedAt);
    }

    [Fact]
    public async Task UnrelatedSuccessfulResponseDoesNotReportCommentSaved()
    {
        await using var provider = Client(_ => Json(HttpStatusCode.OK,
            """{"id":99,"head":"sha","comment":"Unexpected","modifiedAt":"2026-12-19T20:00:00Z","commits":[]}"""));
        var error = await Assert.ThrowsAsync<RegistryApiException>(() =>
            provider.GetRequiredService<IReleaseNotesApi>().SaveAsync(42, "Initial comment", null));
        Assert.Equal(HttpStatusCode.OK, error.StatusCode);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body, string type = "application/json") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

    [Fact]
    public async Task InvalidEnvironmentNeverReachesNetwork()
    {
        await using var provider = Client(_ => throw new InvalidOperationException("Network must not be called"));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => provider.GetRequiredService<IReleaseNotesApi>().ListAsync("other"));
    }
}
