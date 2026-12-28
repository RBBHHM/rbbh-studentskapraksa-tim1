using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;

namespace RBI.Localization.Internal;

internal sealed class CatalogCultureProvider(RbiCultureCatalog catalog, Func<HttpContext, string, Task<bool>> validator)
    : RequestCultureProvider
{
    private readonly CookieRequestCultureProvider _cookie = new();

    public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext context)
    {
        var result = await _cookie.DetermineProviderCultureResult(context);
        var culture = result?.UICultures.FirstOrDefault().Value;
        if (!string.IsNullOrEmpty(culture) && !catalog.SupportedCultures.Contains(culture, StringComparer.OrdinalIgnoreCase)
            && (context.Request.Path.StartsWithSegments("/app") || context.Request.Path.StartsWithSegments("/_blazor")
                || context.Request.Path == "/" || context.Request.Path == "/profile"))
            return await validator(context, culture) ? new ProviderCultureResult(culture) : null;

        // Use the platform's shipped cultures for public requests and browser preferences.
        var browser = new AcceptLanguageHeaderRequestCultureProvider();
        var preferences = result ?? await browser.DetermineProviderCultureResult(context);
        var selected = preferences?.UICultures.Select(item => item.Value?.Split('-')[0])
            .FirstOrDefault(name => catalog.SupportedCultures.Contains(name, StringComparer.OrdinalIgnoreCase));
        return selected is null ? null : new ProviderCultureResult(selected);
    }
}
