namespace RBBH.ConnectedParties.DL.Entities.Registry;

// Pure domain checks for the staged model. Call inside the same serialized
// transaction as the eventual write; these checks do not replace database FKs.
public static class RegistryIntegrity
{
    public static bool IsValidFbaId(string? value) =>
        value is null || (value.Length is >= 1 and <= 10 && value.All(c => c is >= '0' and <= '9'));

    public static string? ValidateTree(IReadOnlyCollection<RelatedPartyLink> links)
    {
        var byId = new Dictionary<long, RelatedPartyLink>();
        foreach (var link in links)
            if (!byId.TryAdd(link.Id, link)) return "DuplicateLinkId";

        foreach (var link in links)
        {
            if (link.DateFrom.HasValue && link.DateTo.HasValue && link.DateFrom > link.DateTo)
                return "InvalidDates";
            switch (link.LinkKind)
            {
                case RegistryLinkKinds.Physical:
                    if (link.IndividualId is null || link.LegalEntityId is not null || link.RootLinkId is not null)
                        return "InvalidPhysicalOwner";
                    break;
                case RegistryLinkKinds.Family:
                    if (link.IndividualId is null || link.LegalEntityId is not null ||
                        link.RootLinkId is not long rootId || !byId.TryGetValue(rootId, out var root) ||
                        root.LinkKind != RegistryLinkKinds.Physical || (link.IsActive && !root.IsActive))
                        return "InvalidFamilyRoot";
                    break;
                case RegistryLinkKinds.Legal:
                    if (link.IndividualId is not null || link.LegalEntityId is null ||
                        link.RootLinkId is not null || link.ParentLinkId is not null ||
                        link.RelationBasis is null || link.RelationBasis.Length > 100)
                        return "InvalidLegalLink";
                    break;
                default: return "InvalidLinkKind";
            }
            if (link.ParentLinkId is long parentId)
            {
                if (!byId.TryGetValue(parentId, out var parent) || parent.LinkKind != link.LinkKind ||
                    parent.RootLinkId != link.RootLinkId || (link.IsActive && !parent.IsActive))
                    return "InvalidParent";
            }
        }
        var complete = new HashSet<long>();
        foreach (var link in links)
        {
            var path = new HashSet<long>();
            var current = link;
            while (!complete.Contains(current.Id))
            {
                if (!path.Add(current.Id)) return "CyclicRelationship";
                if (current.ParentLinkId is not long parentId) break;
                current = byId[parentId];
            }
            complete.UnionWith(path);
        }
        return null;
    }
}
