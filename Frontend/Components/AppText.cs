using RBI.Localization;

namespace RBBH.RelatedPartiesRegister.Web.Components;

// Application text comes from RuntimeResources. Missing resources remain keys; the platform localizer is never a translation fallback.
public sealed class AppText
{
    private readonly RuntimeResources? _runtime;
    public AppText(IRbiLocalizer localizer, RuntimeResources? runtime = null) { _runtime = runtime; }
    public string? Helper(string key) => _runtime?.Helper(key);
    public string? Placeholder(string key) => _runtime?.Placeholder(key);
    public string this[string key]
    {
        get
        {
            var text = _runtime is not null && _runtime.TryGet(key, out var translated) ? translated : key;
            return key is "users.empty-roles" or "users.empty-roles-detail" or "guide.reports.point2"
                or "guide.administration.point1" or "guide.administration.point2"
                ? System.Text.RegularExpressions.Regex.Replace(text, @"\bGuest\b", _ => Role("gost"), System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                : text;
        }
    }
    /// <summary>Display name of an application role: the localized "users.role.{name}" entry when one exists, otherwise the role name the backend supplied.</summary>
    public string Role(string role, string? displayName = null)
    {
        var roleKey = role.Equals("guest", StringComparison.OrdinalIgnoreCase) ? "gost" : role.ToLowerInvariant().Replace('_', '-');
        var key = "users.role." + roleKey;
        if (_runtime is not null && _runtime.TryGet(key, out var translated))
            return translated;
        return string.IsNullOrWhiteSpace(displayName) ? role : displayName;
    }
    /// <summary>Resolve language-pack text and substitute notification parameters.</summary>
    public string Resolve(string key, System.Text.Json.JsonElement parameters = default)
    {
        if (!string.IsNullOrWhiteSpace(key) && System.Text.RegularExpressions.Regex.IsMatch(key, "^[a-z0-9]+(?:[.-][a-z0-9]+)*$"))
        {
            var text = this[key];
            if (text != key) return RuntimeResources.Fill(text, parameters);
        }
        return _runtime is not null && _runtime.TryGet(key, out var runtime)
            ? RuntimeResources.Fill(runtime, parameters) : key;
    }
    public string Format(string key, params object?[] arguments)
    {
        if (_runtime is not null && _runtime.TryGet(key, out var value))
        {
            try { return string.Format(System.Globalization.CultureInfo.CurrentUICulture, value, arguments); }
            catch (FormatException) { /* Invalid database templates return their resource key. */ }
        }
        return key;
    }
}
