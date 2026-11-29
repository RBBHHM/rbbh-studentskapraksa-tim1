using System.Globalization;
using RBI.Localization;

namespace RBBH.RelatedPartiesRegister.Web.Api;

internal static class RuntimeCultures
{
    private static readonly HashSet<string> KnownCultures = CultureInfo.GetCultures(CultureTypes.AllCultures)
        .Select(culture => culture.Name).Where(name => name.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool IsKnown(string code) => code.Length <= 10 && KnownCultures.Contains(code);

    public static async Task<bool> IsEnabledAsync(HttpContext context, string code)
    {
        if (!IsKnown(code)) return false;
        var catalog = context.RequestServices.GetRequiredService<RbiCultureCatalog>();
        try
        {
            var api = context.RequestServices.GetRequiredService<ILocalizationApi>();
            var languages = (await api.LanguagesAsync(context.RequestAborted)).Items;
            if (languages.Count > 0)
                return languages.Any(language => language.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        }
        catch (RegistryApiException) { }
        return catalog.SupportedCultures.Contains(code, StringComparer.OrdinalIgnoreCase);
    }
}
