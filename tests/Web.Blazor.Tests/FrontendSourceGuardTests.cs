using System.Text.Json;
using System.Text.RegularExpressions;

namespace Web.Blazor.Tests;

/// <summary>Build-time guards: no literal visible text, no literal business options, no unknown resource keys.</summary>
public sealed class FrontendSourceGuardTests
{
    private static readonly string Frontend = FindFrontend();

    // Business option lists still in source. Each entry is tracked debt: remove it when the list is served by a code list.
    private static readonly HashSet<string> KnownHardcodedBusinessLists =
    [
        "Components/Pages/Period.razor|Statuses",
        "Components/Pages/Guide.razor|States",
    ];

    private static string FindFrontend()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RelatedPartiesRegister.slnx"))) directory = directory.Parent;
        return Path.Combine(directory!.FullName, "Frontend");
    }

    private static IEnumerable<(string Path, string Text)> Sources(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(Frontend, "Components"), pattern, SearchOption.AllDirectories)
            .Select(file => (Path.GetRelativePath(Frontend, file).Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllText(file)));

    private static string Markup(string razor)
    {
        razor = Regex.Replace(razor, @"@\*.*?\*@", " ", RegexOptions.Singleline);
        razor = Regex.Replace(razor, @"<!--.*?-->", " ", RegexOptions.Singleline);
        razor = Regex.Replace(razor, @"<(script|style)\b.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var code = razor.IndexOf("@code", StringComparison.Ordinal);
        return code < 0 ? razor : razor[..code];
    }

    private static readonly Regex TextNode = new(@">([^<>@{}]*\p{L}{2,}[^<>@{}]*)<");

    // Attribute names ending in one of these words (CancelLabel, NextAccessibleLabel, ...), not just
    // an exact match, so compound names already used in this codebase are covered too.
    private static readonly Regex AttributeAssignment = new(@"\b(\w*?(?:title|placeholder|aria-label|alt|AccessibleLabel|Label|Title|Description|Eyebrow|Text|Message))=""([^""@]*\p{L}{3,}[^""@]*)""");

    [Fact]
    public void MarkupContainsNoLiteralVisibleText()
    {
        var found = new List<string>();
        foreach (var (path, text) in Sources("*.razor"))
        {
            var markup = Markup(text);
            found.AddRange(TextNode.Matches(markup).Select(m => $"{path}: text '{m.Groups[1].Value.Trim()}'").Where(item => !item.EndsWith("''")));
            found.AddRange(AttributeAssignment.Matches(markup).Where(m => !Regex.IsMatch(m.Groups[2].Value, @"^[\w\-./#:]+$")).Select(m => $"{path}: {m.Groups[1].Value}='{m.Groups[2].Value}'"));
        }
        Assert.True(found.Count == 0, "Use localization resource keys instead of literal text:\n" + string.Join('\n', found));
    }

    [Fact]
    public void FormsDoNotRepeatFieldMessagesInAValidationSummary()
    {
        var offenders = Sources("*.razor").Where(source => Markup(source.Text).Contains("<ValidationSummary", StringComparison.Ordinal)).Select(source => source.Path).ToArray();
        Assert.True(offenders.Length == 0, "Use <FormSummary> (form-level messages only):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void MarkupHasNoLiteralSelectOptionsAndNoNewHardcodedBusinessLists()
    {
        var literalOption = new Regex(@"<option\b[^>]*\bvalue=""([^""@][^""]*)""");
        var staticList = new Regex(@"static readonly (?:string|int)\[\]\s+(\w+)\s*=\s*\[\s*""");
        var found = new List<string>();
        foreach (var (path, text) in Sources("*.razor"))
        {
            found.AddRange(literalOption.Matches(Markup(text)).Select(m => $"{path}: <option value='{m.Groups[1].Value}'>"));
            foreach (Match match in staticList.Matches(text))
                if (!KnownHardcodedBusinessLists.Contains($"{path}|{match.Groups[1].Value}") && !match.Groups[1].Value.EndsWith("Keys", StringComparison.Ordinal) && !match.Groups[1].Value.StartsWith("Columns", StringComparison.Ordinal))
                    found.Add($"{path}: static list '{match.Groups[1].Value}' - source business options from a code list");
        }
        Assert.True(found.Count == 0, string.Join('\n', found));
    }

    // Matches `fooLabel = "some text"` / `Title = "some text"` style assignments (field initializers,
    // default parameter values, object-initializer properties) whose declared name suggests display text.
    private static readonly Regex DisplayAssignment = new(@"\b(\w*(?:Label|Title|Description|Eyebrow|Text|Message))\s*=\s*""([^""@]*\p{L}{3,}[^""@]*)""");

    // A resource key itself (e.g. "reports.periods-empty") assigned to a variable for later lookup via
    // T[...] is not display text — it is data describing which display text to fetch.
    private static readonly Regex ResourceKeyShape = new(@"^[a-z][a-z0-9]*(?:[.-][a-z][a-z0-9]*)+$");

    [Fact]
    public void CodeBlockContainsNoLiteralDisplayText()
    {
        var found = new List<string>();
        foreach (var (path, text) in Sources("*.razor"))
        {
            var markup = Markup(text);
            var code = text[markup.Length..];
            foreach (Match match in DisplayAssignment.Matches(code))
            {
                var name = match.Groups[1].Value;
                var value = match.Groups[2].Value;
                if (ResourceKeyShape.IsMatch(value)) continue;
                if (markup.Contains(name, StringComparison.Ordinal))
                    found.Add($"{path}: '{name}' = '{value}'");
            }
        }
        Assert.True(found.Count == 0, "Use localization resource keys instead of literal text in @code:\n" + string.Join('\n', found));
    }

    [Fact]
    public void CSharpSourceContainsNoLiteralDisplayText()
    {
        var found = new List<string>();
        foreach (var (path, text) in Sources("*.cs"))
        {
            foreach (Match match in DisplayAssignment.Matches(text))
            {
                var value = match.Groups[2].Value;
                if (ResourceKeyShape.IsMatch(value)) continue;
                found.Add($"{path}: '{match.Groups[1].Value}' = '{value}'");
            }
        }
        Assert.True(found.Count == 0, "Use localization resource keys instead of literal text:\n" + string.Join('\n', found));
    }

    [Fact]
    public void EveryLiteralResourceKeyExistsInAllThreeCatalogs()
    {
        var keys = new List<HashSet<string>>();
        foreach (var culture in new[] { "bs", "en", "de" })
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Frontend, "Localization", culture + ".json")));
            keys.Add(document.RootElement.GetProperty("translations").EnumerateObject().Select(item => item.Name).ToHashSet());
        }
        var used = new Regex(@"\bT\[""([^""]+)""\]|\bT\.Format\(""([^""]+)""");
        var missing = Sources("*.razor").Concat(Sources("*.cs"))
            .SelectMany(source => used.Matches(source.Text).Select(m => (source.Path, Key: m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)))
            .Where(item => keys.Any(set => !set.Contains(item.Key)))
            .Select(item => $"{item.Path}: {item.Key}").Distinct().ToArray();
        Assert.True(missing.Length == 0, "Missing resource keys:\n" + string.Join('\n', missing));
    }

    // Regression tests for the three blind spots closed above — inline samples, not real source
    // files, so they prove the regex catches the bug without depending on (or polluting) the tree.

    [Fact]
    public void AttributeRegex_MatchesCompoundLabelAttributeNames()
    {
        Assert.Matches(AttributeAssignment, @"<RbiButton CancelLabel=""Some literal text"" />");
        Assert.Matches(AttributeAssignment, @"<RbiPager NextAccessibleLabel=""Go to next page"" />");
        Assert.Matches(AttributeAssignment, @"<RbiButton Label=""Some literal text"" />");
        Assert.DoesNotMatch(AttributeAssignment, @"<RbiButton CancelLabel=""@T[""cancel""]"" />");
    }

    [Fact]
    public void CodeBlockContainsNoLiteralDisplayText_FlagsLiteralInCodeBlock_ButNotResourceKeysOrUnreferencedFields()
    {
        const string rendered = """
            <p>@_statusLabel</p>
            @code { private string _statusLabel = "Some literal text"; }
            """;
        const string internalOnly = """
            <p>@_other</p>
            @code { private string _statusLabel = "Some literal text"; }
            """;
        const string resourceKey = """
            <p>@T[_statusLabel]</p>
            @code { private string _statusLabel = "reports.periods-empty"; }
            """;

        bool Flags(string razor)
        {
            var markup = Markup(razor);
            var code = razor[markup.Length..];
            foreach (Match match in DisplayAssignment.Matches(code))
                if (!ResourceKeyShape.IsMatch(match.Groups[2].Value) && markup.Contains(match.Groups[1].Value, StringComparison.Ordinal))
                    return true;
            return false;
        }

        Assert.True(Flags(rendered));
        Assert.False(Flags(internalOnly));
        Assert.False(Flags(resourceKey));
    }

    [Fact]
    public void CSharpSourceContainsNoLiteralDisplayText_FlagsLiteralDefaultParameter()
    {
        // Mirrors the exact shape of the AuditChange.cs bug this hardening generalizes: a hardcoded
        // English default on a parameter whose name suggests display text, not a bare "yes"/"no".
        const string source = """
            public static class SomeFormatter
            {
                public static string Compare(string unavailableLabel = "Unavailable reference") => unavailableLabel;
            }
            """;
        var matches = DisplayAssignment.Matches(source).Where(m => !ResourceKeyShape.IsMatch(m.Groups[2].Value)).ToArray();
        Assert.NotEmpty(matches);
        Assert.Contains(matches, m => m.Groups[1].Value == "unavailableLabel" && m.Groups[2].Value == "Unavailable reference");
    }
}
