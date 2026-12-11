namespace RBBH.RelatedPartiesRegister.Web.Api;

// One instance per page. Never share a user's options across circuits.
public sealed class EditorOptionsCache
{
    private readonly Dictionary<string, (DateTime Expires, IReadOnlyList<ReferenceOption> Items)> _options = new();

    public async Task<IReadOnlyList<ReferenceOption>> GetAsync(IRelatedPersonsApi api, string category, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_options.TryGetValue(category, out var hit) && hit.Expires > DateTime.UtcNow) return hit.Items;
        var items = await api.OptionsAsync(category, token);
        if (items.Count > 0) _options[category] = (DateTime.UtcNow.AddSeconds(30), items);
        return items;
    }
}
