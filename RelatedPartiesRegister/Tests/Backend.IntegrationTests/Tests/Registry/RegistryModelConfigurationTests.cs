using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using RBBH.ConnectedParties.DL.Entities.Registry;
using RBBH.ConnectedParties.DL.Persistence;

namespace IntegrationTests.Tests.Registry;

public sealed class RegistryModelConfigurationTests
{
    private sealed class RegistryTestContext(DbContextOptions<RegistryTestContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity>()
                .ToTable("LEGAL_ENTITIES", "dbo");
            RegistryModelConfiguration.Configure(model, true);
        }
    }

    [Fact]
    public void StagedModelPreservesIdentifierAndDeleteContracts()
    {
        using var db = new RegistryTestContext(new DbContextOptionsBuilder<RegistryTestContext>()
            .UseSqlServer("Server=localhost;Database=RegistryMetadataOnly;Integrated Security=true;TrustServerCertificate=true")
            .Options);
        var model = db.Model;
        var individual = model.FindEntityType(typeof(Individual))!;
        var link = model.FindEntityType(typeof(RelatedPartyLink))!;
        Assert.Equal("INDIVIDUALS", individual.GetTableName());
        Assert.Equal("RELATED_PARTY_LINKS", link.GetTableName());
        Assert.Equal(10, individual.FindProperty(nameof(Individual.FBAId))!.GetMaxLength());
        Assert.True(individual.FindProperty(nameof(Individual.ModifiedAt))!.IsConcurrencyToken);
        Assert.True(link.FindProperty(nameof(RelatedPartyLink.ModifiedAt))!.IsConcurrencyToken);
        Assert.Equal(4, link.GetForeignKeys().Count());
        Assert.All(link.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.NoAction, fk.DeleteBehavior));
        Assert.Equal(3, individual.GetIndexes().Count(index => index.IsUnique));
        Assert.Equal(1, model.FindSequence("IndividualsIdSequence", "dbo")!.IncrementBy);
        Assert.Equal(1, model.FindSequence("RelatedPartyLinksIdSequence", "dbo")!.IncrementBy);
        Assert.Equal(ValueGenerated.OnAdd, individual.FindProperty(nameof(Individual.Id))!.ValueGenerated);
        Assert.Equal(ValueGenerated.OnAdd, link.FindProperty(nameof(RelatedPartyLink.Id))!.ValueGenerated);
    }
}
