using RBBH.ConnectedParties.DL.Entities.Registry;

namespace IntegrationTests.Tests.Registry;

public sealed class RegistryIntegrityTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("0", true)]
    [InlineData("0000000001", true)]
    [InlineData("12345678901", false)]
    [InlineData("", false)]
    [InlineData("12 ", false)]
    [InlineData("١٢", false)]
    public void FbaContract(string? value, bool expected) =>
        Assert.Equal(expected, RegistryIntegrity.IsValidFbaId(value));

    private static RelatedPartyLink Physical(long id, long? parent = null) =>
        new() { Id = id, IndividualId = id, LinkKind = RegistryLinkKinds.Physical, ParentLinkId = parent };
    private static RelatedPartyLink Family(long id, long root, long? parent = null) =>
        new() { Id = id, IndividualId = id, LinkKind = RegistryLinkKinds.Family, RootLinkId = root, ParentLinkId = parent };

    [Fact]
    public void NestedFamilyIsValid() =>
        Assert.Null(RegistryIntegrity.ValidateTree(new[] { Physical(1), Family(2, 1), Family(3, 1, 2) }));

    [Fact]
    public void CrossRootParentIsRejected() =>
        Assert.Equal("InvalidParent", RegistryIntegrity.ValidateTree(new[] { Physical(1), Physical(2), Family(3, 1), Family(4, 2, 3) }));

    [Fact]
    public void CycleIsRejected() =>
        Assert.Equal("CyclicRelationship", RegistryIntegrity.ValidateTree(new[] { Physical(1, 2), Physical(2, 1) }));

    [Fact]
    public void InactiveParentIsRejected()
    {
        var root = Physical(1);
        root.IsActive = false;
        Assert.Equal("InvalidFamilyRoot", RegistryIntegrity.ValidateTree(new[] { root, Family(2, 1) }));
    }
}
