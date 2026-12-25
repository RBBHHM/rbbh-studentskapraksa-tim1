namespace RBBH.ConnectedParties.DL.Entities.Registry;

// Staged persistence models. Not registered in the live DbContext until the
// additive EF migration and compatibility services are ready.
public sealed class Individual
{
    public long Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Residency { get; set; } = string.Empty;
    public string? JMBG { get; set; }
    public string? PassportNumber { get; set; }
    public string? FBAId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime? ModifiedAt { get; set; }
    public string? ModifiedBy { get; set; }
}

public static class RegistryLinkKinds
{
    public const string Physical = "PHYSICAL";
    public const string Legal = "LEGAL";
    public const string Family = "FAMILY";
}

public sealed class RelatedPartyLink
{
    public long Id { get; set; }
    public string LinkKind { get; set; } = string.Empty;
    public long? IndividualId { get; set; }
    public long? LegalEntityId { get; set; }
    public long? RootLinkId { get; set; }
    public long? ParentLinkId { get; set; }
    public string? RelationBasis { get; set; }
    public string? SpecialRelationBasis { get; set; }
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public bool? IsIdentifiedStaff { get; set; }
    public bool? ConnectedWithBank { get; set; }
    public bool? SpecialRelationshipWithBank { get; set; }
    public bool? SpecialContract { get; set; }
    public bool? MalusClawback { get; set; }
    public bool? DeclarationNoFamilyMembers { get; set; }
    public string? Status { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateTime? HrExpiryNotifiedFor { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime? ModifiedAt { get; set; }
    public string? ModifiedBy { get; set; }
}

public sealed class RegistryMigrationMap
{
    public string SourceTable { get; set; } = string.Empty;
    public long SourceId { get; set; }
    public long? IndividualId { get; set; }
    public long? LegalEntityId { get; set; }
    public long LinkId { get; set; }
}
