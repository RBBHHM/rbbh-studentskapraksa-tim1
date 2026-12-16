using System.Collections.Frozen;
using System.Text.Json;

namespace RBBH.ConnectedParties.Localization;

/// <summary>Resolves request-scoped codebook text. Embedded data describes existing resource contracts.</summary>
public static class BackendMessages
{
    private static readonly Dictionary<string, Dictionary<string, string>> DisplayResources = LoadDisplay();
    private static readonly FrozenDictionary<string, string> Resources = Load();
    private static readonly AsyncLocal<IReadOnlyDictionary<string, string>?> Current = new();
    public static IReadOnlyDictionary<string, string> All => Resources;

    public static IDisposable Use(IReadOnlyDictionary<string, string> labels)
    {
        var previous = Current.Value; Current.Value = labels; return new Scope(previous);
    }

    public static string Display(string key, string fallback, string? language = null)
    {
        if (Current.Value?.TryGetValue(key, out var label) == true) return label;
        return key;
    }

    private static Dictionary<string, Dictionary<string, string>> LoadDisplay()
    {
        using var stream = typeof(BackendMessages).Assembly.GetManifestResourceStream("DisplayMessages.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    }

    public static string Message(string key, params object?[] parameters)
    {
        if (Current.Value?.TryGetValue(key, out var template) != true || template is null) return key;
        if (parameters.Length == 0) return template;
        try { return string.Format(System.Globalization.CultureInfo.InvariantCulture, template, parameters); }
        catch (FormatException) { return key; }
    }

    private sealed class Scope(IReadOnlyDictionary<string, string>? previous) : IDisposable
    { public void Dispose() => Current.Value = previous; }

    public static string Text(string code)
    {
        var key = "errors." + code.Replace('_', '.');
        return Message(Resources.ContainsKey(key) ? key : "errors.request.invalid.detail");
    }
    private static FrozenDictionary<string, string> Load()
    {
        var assembly = typeof(BackendMessages).Assembly;
        var name = assembly.GetManifestResourceNames().Single(value => value.EndsWith(".Localization.BackendMessages.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        var resources = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        return resources.Concat(DisplayResources["BS"]).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
