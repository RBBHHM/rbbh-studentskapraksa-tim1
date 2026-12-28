using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.Registry;

namespace RBBH.ConnectedParties.DL.Persistence;

// Staged configuration; invoke only with the coordinated schema migration.
internal static class RegistryModelConfiguration
{
    internal static void Configure(ModelBuilder model, bool isSqlServer)
    {
        var i = model.Entity<Individual>();
        i.ToTable("INDIVIDUALS", "dbo", t => t.HasCheckConstraint("CK_INDIVIDUALS_FBA",
            "FBA_ID IS NULL OR (DATALENGTH(FBA_ID) BETWEEN 2 AND 20 AND FBA_ID COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^0-9]%' AND DATALENGTH(FBA_ID)=DATALENGTH(RTRIM(FBA_ID)))"));
        i.HasKey(x => x.Id).HasName("PK_INDIVIDUALS");
        i.Property(x => x.Id).HasColumnName("ID");
        if (isSqlServer)
        {
            model.HasSequence<long>("IndividualsIdSequence", "dbo").IncrementsBy(1);
            i.Property(x => x.Id).UseHiLo("IndividualsIdSequence", "dbo");
        }
        i.Property(x => x.FirstName).HasColumnName("FIRST_NAME").HasMaxLength(100).IsRequired();
        i.Property(x => x.LastName).HasColumnName("LAST_NAME").HasMaxLength(100).IsRequired();
        i.Property(x => x.Residency).HasColumnName("RESIDENCY").HasMaxLength(20).IsRequired();
        i.Property(x => x.JMBG).HasColumnName("JMBG").HasMaxLength(13);
        i.Property(x => x.PassportNumber).HasColumnName("PASSPORT_NUMBER").HasMaxLength(50).UseCollation("Latin1_General_100_CI_AS");
        i.Property(x => x.FBAId).HasColumnName("FBA_ID").HasMaxLength(10).UseCollation("Latin1_General_100_CI_AS");
        i.HasIndex(x => x.JMBG).HasDatabaseName("UX_INDIVIDUALS_JMBG").IsUnique().HasFilter("IS_ACTIVE=1 AND JMBG IS NOT NULL");
        i.HasIndex(x => x.FBAId).HasDatabaseName("UX_INDIVIDUALS_FBA").IsUnique().HasFilter("IS_ACTIVE=1 AND FBA_ID IS NOT NULL");
        i.HasIndex(x => x.PassportNumber).HasDatabaseName("UX_INDIVIDUALS_PASS").IsUnique().HasFilter("IS_ACTIVE=1 AND PASSPORT_NUMBER IS NOT NULL");
        var l = model.Entity<RelatedPartyLink>();
        l.ToTable("RELATED_PARTY_LINKS", "dbo", t =>
        {
            t.HasCheckConstraint("CK_RPL_KIND", "(LINK_KIND=N'PHYSICAL' AND INDIVIDUAL_ID IS NOT NULL AND LEGAL_ENTITY_ID IS NULL AND ROOT_LINK_ID IS NULL) OR (LINK_KIND=N'FAMILY' AND INDIVIDUAL_ID IS NOT NULL AND LEGAL_ENTITY_ID IS NULL AND ROOT_LINK_ID IS NOT NULL) OR (LINK_KIND=N'LEGAL' AND INDIVIDUAL_ID IS NULL AND LEGAL_ENTITY_ID IS NOT NULL AND ROOT_LINK_ID IS NULL AND PARENT_LINK_ID IS NULL AND RELATION_BASIS IS NOT NULL AND DATALENGTH(RELATION_BASIS)<=200)");
            t.HasCheckConstraint("CK_RPL_DATES", "DATE_TO>=DATE_FROM");
            t.HasCheckConstraint("CK_RPL_SELF", "ID<>PARENT_LINK_ID AND ID<>ROOT_LINK_ID");
        });
        l.HasKey(x => x.Id).HasName("PK_RELATED_PARTY_LINKS");
        l.Property(x => x.Id).HasColumnName("ID");
        if (isSqlServer)
        {
            model.HasSequence<long>("RelatedPartyLinksIdSequence", "dbo").IncrementsBy(1);
            l.Property(x => x.Id).UseHiLo("RelatedPartyLinksIdSequence", "dbo");
        }
        l.Property(x => x.LinkKind).HasColumnName("LINK_KIND").HasMaxLength(20).IsRequired();
        l.Property(x => x.IndividualId).HasColumnName("INDIVIDUAL_ID");
        l.Property(x => x.LegalEntityId).HasColumnName("LEGAL_ENTITY_ID");
        l.Property(x => x.RootLinkId).HasColumnName("ROOT_LINK_ID");
        l.Property(x => x.ParentLinkId).HasColumnName("PARENT_LINK_ID");
        l.Property(x => x.RelationBasis).HasColumnName("RELATION_BASIS").HasMaxLength(500);
        l.Property(x => x.SpecialRelationBasis).HasColumnName("SPECIAL_RELATION_BASIS").HasMaxLength(500);
        l.Property(x => x.DateFrom).HasColumnName("DATE_FROM");
        l.Property(x => x.DateTo).HasColumnName("DATE_TO");
        l.Property(x => x.IsIdentifiedStaff).HasColumnName("IS_IDENTIFIED_STAFF");
        l.Property(x => x.ConnectedWithBank).HasColumnName("CONNECTED_WITH_BANK");
        l.Property(x => x.SpecialRelationshipWithBank).HasColumnName("SPECIAL_RELATIONSHIP_WITH_BANK");
        l.Property(x => x.SpecialContract).HasColumnName("SPECIAL_CONTRACT");
        l.Property(x => x.MalusClawback).HasColumnName("MALUS_CLAWBACK");
        l.Property(x => x.DeclarationNoFamilyMembers).HasColumnName("DECLARATION_NO_FAMILY_MEMBERS");
        l.Property(x => x.Status).HasColumnName("STATUS").HasMaxLength(50);
        l.Property(x => x.VerifiedBy).HasColumnName("VERIFIED_BY").HasMaxLength(100);
        l.Property(x => x.VerifiedAt).HasColumnName("VERIFIED_AT");
        l.Property(x => x.HrExpiryNotifiedFor).HasColumnName("HR_EXPIRY_NOTIFIED_FOR");
        l.HasOne<Individual>().WithMany().HasForeignKey(x => x.IndividualId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_INDIVIDUAL");
        l.HasOne<global::RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity>().WithMany().HasForeignKey(x => x.LegalEntityId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_LEGAL");
        l.HasOne<RelatedPartyLink>().WithMany().HasForeignKey(x => x.ParentLinkId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_PARENT");
        l.HasOne<RelatedPartyLink>().WithMany().HasForeignKey(x => x.RootLinkId).OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_ROOT");
        i.Property(x => x.IsActive).HasColumnName("IS_ACTIVE");
        i.Property(x => x.CreatedAt).HasColumnName("CREATED_AT");
        i.Property(x => x.CreatedBy).HasColumnName("CREATED_BY").HasMaxLength(100).IsRequired();
        i.Property(x => x.ModifiedAt).HasColumnName("MODIFIED_AT").IsConcurrencyToken();
        i.Property(x => x.ModifiedBy).HasColumnName("MODIFIED_BY").HasMaxLength(100);
        l.Property(x => x.IsActive).HasColumnName("IS_ACTIVE");
        l.Property(x => x.CreatedAt).HasColumnName("CREATED_AT");
        l.Property(x => x.CreatedBy).HasColumnName("CREATED_BY").HasMaxLength(100).IsRequired();
        l.Property(x => x.ModifiedAt).HasColumnName("MODIFIED_AT").IsConcurrencyToken();
        l.Property(x => x.ModifiedBy).HasColumnName("MODIFIED_BY").HasMaxLength(100);
        var m = model.Entity<RegistryMigrationMap>();
        m.ToTable("REGISTRY_MIGRATION_MAP", "dbo");
        m.HasKey(x => new { x.SourceTable, x.SourceId }).HasName("PK_REGISTRY_MIGRATION_MAP");
        m.Property(x => x.SourceTable).HasColumnName("SOURCE_TABLE").HasMaxLength(30);
        m.Property(x => x.SourceId).HasColumnName("SOURCE_ID");
        m.Property(x => x.IndividualId).HasColumnName("INDIVIDUAL_ID");
        m.Property(x => x.LegalEntityId).HasColumnName("LEGAL_ENTITY_ID");
        m.Property(x => x.LinkId).HasColumnName("LINK_ID");
        m.HasAlternateKey(x => x.LinkId).HasName("UQ_REGISTRY_MIGRATION_LINK");
    }
}
