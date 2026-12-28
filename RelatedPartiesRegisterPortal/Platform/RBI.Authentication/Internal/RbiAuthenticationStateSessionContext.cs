using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;

namespace RBI.Authentication.Internal;

internal sealed class RbiAuthenticationStateSessionContext(
    AuthenticationStateProvider authenticationStateProvider,
    IHttpContextAccessor httpContextAccessor) : IRbiAuthenticationSessionContext
{
    public async ValueTask<string?> GetSessionIdAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Request middleware runs before the Razor renderer initializes authentication state.
        if (httpContextAccessor.HttpContext is { Response.HasStarted: false } request)
            return ReadSessionId(request.User);

        var state = await authenticationStateProvider.GetAuthenticationStateAsync();
        return ReadSessionId(state.User);
    }

    private static string? ReadSessionId(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated is true
            ? user.FindFirst(RbiAuthenticationSchemes.SessionClaim)?.Value
            : null;
}
