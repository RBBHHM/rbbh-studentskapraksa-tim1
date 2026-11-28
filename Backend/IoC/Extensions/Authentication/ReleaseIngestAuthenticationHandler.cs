using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace RBBH.ConnectedParties.IoC.Extensions.Authentication;

internal sealed class ReleaseIngestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IConfiguration configuration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string SchemeName = "ReleaseIngest";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var expected = configuration["ReleaseNotes:IngestToken"];
        if (string.IsNullOrWhiteSpace(expected) || expected.Length < 32 ||
            !Request.Headers.TryGetValue("X-Release-Token", out var provided) || provided.Count != 1 ||
            !CryptographicOperations.FixedTimeEquals(Digest(provided.ToString()), Digest(expected)))
            return Task.FromResult(AuthenticateResult.NoResult());

        var actor = new ClaimsPrincipal(new ClaimsIdentity(authenticationType: SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(actor, SchemeName)));
    }

    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
