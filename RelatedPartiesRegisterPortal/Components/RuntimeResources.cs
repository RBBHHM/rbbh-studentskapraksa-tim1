using System.Globalization;
using System.Text.Json;
using RBBH.RelatedPartiesRegister.Web.Api;

namespace RBBH.RelatedPartiesRegister.Web.Components;

/// <summary>
/// Backend-owned language-pack text (notification, validation and workflow wording served by GET api/localization/resources/{language}).
/// Loaded per circuit and refreshed after a short time so administrative edits become visible without a restart.
/// A failed refresh keeps the most recent pack for the same culture.
/// </summary>
public sealed class RuntimeResources(ILocalizationApi api)
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(2), Retry = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _loadGate = new(1);
    private Dictionary<string, RuntimeResource> _values = new(StringComparer.OrdinalIgnoreCase);
    private string _culture = string.Empty;
    private DateTime _loadedAt = DateTime.MinValue;
    private bool _failed;
    public IReadOnlyList<RuntimeLanguage>? Languages { get; private set; }
    public bool HasResources => _values.Count > 0;
    public event Action? Changed;

    /// <summary>Loads (or refreshes) the pack for the current UI culture. Failures keep the previous values and retry later.</summary>
    public async Task EnsureAsync(CancellationToken token = default, bool force = false)
    {
        var culture = CultureInfo.CurrentUICulture.Name.ToUpperInvariant();
        await _loadGate.WaitAsync(token);
        try
        {
            var age = DateTime.UtcNow - _loadedAt;
            if (!force && culture == _culture && age < (_failed ? Retry : Fresh)) return;
            await Task.WhenAll(RefreshLanguagesAsync(token), RefreshResourcesAsync(culture, token));
            _culture = culture;
            _loadedAt = DateTime.UtcNow;
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private async Task RefreshLanguagesAsync(CancellationToken token)
    {
        try
        {
            var languages = (await api.LanguagesAsync(token)).Items;
            Languages = languages.Count > 0 ? languages : null;
            Changed?.Invoke();
        }
        catch (RegistryApiException) { /* Keep the last successful language catalog. */ }
    }

    private async Task RefreshResourcesAsync(string culture, CancellationToken token)
    {
        try
        {
            var pack = await api.ResourcesAsync(culture, token);
            _values = pack.Items.ToDictionary(item => item.ResourceKey, StringComparer.OrdinalIgnoreCase);
            _failed = false;
            Changed?.Invoke();
        }
        catch (RegistryApiException)
        {
            _failed = true;
            if (culture != _culture && _values.Count > 0)
            {
                _values = new(StringComparer.OrdinalIgnoreCase);
                Changed?.Invoke();
            }
        }
    }

    public ReferenceOption LocalizeRelationshipBasis(ReferenceOption option)
    {
        var key = "legal.basis." + option.Kod.ToLowerInvariant();
        // Administrative resources for custom codebook values take precedence.
        if (TryGet(key, out var label))
            return option with { Naziv = label, Opis = Helper(key) };

        // The existing statutory resources use compact keys (e.g. ZOB-2-V-5).
        var compact = "basis." + string.Concat(option.Kod.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        if (TryGet(compact + ".label", out label))
            return option with
            {
                Naziv = label,
                Opis = TryGet(compact + ".description", out var description) ? description : Helper(compact + ".label")
            };
        return option with { Naziv = key, Opis = null };
    }

    public bool TryGet(string key, out string text)
    {
        text = _values.GetValueOrDefault(key)?.Label!;
        return text is not null;
    }
    public string? Helper(string key) => _values.GetValueOrDefault(key)?.Helper;
    public string? Placeholder(string key) => _values.GetValueOrDefault(key)?.Placeholder;

    /// <summary>Replaces <c>{name}</c> placeholders with the notification's parameters; unknown placeholders stay visible rather than disappearing.</summary>
    public static string Fill(string template, JsonElement parameters)
    {
        if (parameters.ValueKind != JsonValueKind.Object) return template;
        foreach (var property in parameters.EnumerateObject())
            template = template.Replace("{" + property.Name + "}", property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.ToString(), StringComparison.OrdinalIgnoreCase);
        return template;
    }
}
