using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

#nullable disable

namespace RBBH.ConnectedParties.Api.Migrations.Registry;

// Frozen baseline for the isolated additive migration, not the application's live snapshot.
[DbContext(typeof(RegistryMigrationContext))]
public sealed class RegistryMigrationContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder model) => BuildBaseline(model);

    internal static void BuildBaseline(ModelBuilder model)
    {
        model.HasAnnotation("ProductVersion", "10.0.3").HasAnnotation("Relational:MaxIdentifierLength", 128);
        SqlServerModelBuilderExtensions.UseIdentityColumns(model);
        model.HasSequence<long>("IndividualsIdSequence", "dbo").IncrementsBy(1);
        model.HasSequence<long>("RelatedPartyLinksIdSequence", "dbo").IncrementsBy(1);

        model.Entity("RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity", b =>
        {
            b.Property<long>("Id").ValueGeneratedNever().HasColumnType("bigint").HasColumnName("ID");
            b.HasKey("Id");
            b.ToTable("LEGAL_ENTITIES", "dbo", table => table.ExcludeFromMigrations());
        });
        model.Entity("RBBH.ConnectedParties.DL.Entities.Registry.Individual", b =>
        {
            b.Property<long>("Id").ValueGeneratedOnAdd().HasColumnType("bigint").HasColumnName("ID");
            SqlServerPropertyBuilderExtensions.UseHiLo(b.Property<long>("Id"), "IndividualsIdSequence", "dbo");
            b.Property<string>("FirstName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("FIRST_NAME");
            b.Property<string>("LastName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("LAST_NAME");
            b.Property<string>("Residency").IsRequired().HasMaxLength(20).HasColumnType("nvarchar(20)").HasColumnName("RESIDENCY");
            b.Property<string>("JMBG").HasMaxLength(13).HasColumnType("nvarchar(13)").HasColumnName("JMBG");
            b.Property<string>("PassportNumber").HasMaxLength(50).HasColumnType("nvarchar(50)").HasColumnName("PASSPORT_NUMBER").UseCollation("Latin1_General_100_CI_AS");
            b.Property<string>("FBAId").HasMaxLength(10).HasColumnType("nvarchar(10)").HasColumnName("FBA_ID").UseCollation("Latin1_General_100_CI_AS");
            b.Property<bool>("IsActive").HasColumnType("bit").HasColumnName("IS_ACTIVE");
            b.Property<DateTime>("CreatedAt").HasColumnType("datetime2").HasColumnName("CREATED_AT");
            b.Property<string>("CreatedBy").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("CREATED_BY");
            b.Property<DateTime?>("ModifiedAt").IsConcurrencyToken().HasColumnType("datetime2").HasColumnName("MODIFIED_AT");
            b.Property<string>("ModifiedBy").HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("MODIFIED_BY");
            b.HasKey("Id").HasName("PK_INDIVIDUALS");
            b.HasIndex("JMBG").IsUnique().HasDatabaseName("UX_INDIVIDUALS_JMBG").HasFilter("IS_ACTIVE=1 AND JMBG IS NOT NULL");
            b.HasIndex("FBAId").IsUnique().HasDatabaseName("UX_INDIVIDUALS_FBA").HasFilter("IS_ACTIVE=1 AND FBA_ID IS NOT NULL");
            b.HasIndex("PassportNumber").IsUnique().HasDatabaseName("UX_INDIVIDUALS_PASS").HasFilter("IS_ACTIVE=1 AND PASSPORT_NUMBER IS NOT NULL");
            b.ToTable("INDIVIDUALS", "dbo", t => t.HasCheckConstraint("CK_INDIVIDUALS_FBA", "FBA_ID IS NULL OR (DATALENGTH(FBA_ID) BETWEEN 2 AND 20 AND FBA_ID COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^0-9]%' AND DATALENGTH(FBA_ID)=DATALENGTH(RTRIM(FBA_ID)))"));
        });
        model.Entity("RBBH.ConnectedParties.DL.Entities.Registry.RelatedPartyLink", b =>
        {
            b.Property<long>("Id").ValueGeneratedOnAdd().HasColumnType("bigint").HasColumnName("ID");
            SqlServerPropertyBuilderExtensions.UseHiLo(b.Property<long>("Id"), "RelatedPartyLinksIdSequence", "dbo");
            b.Property<string>("LinkKind").IsRequired().HasMaxLength(20).HasColumnType("nvarchar(20)").HasColumnName("LINK_KIND");
            b.Property<long?>("IndividualId").HasColumnType("bigint").HasColumnName("INDIVIDUAL_ID");
            b.Property<long?>("LegalEntityId").HasColumnType("bigint").HasColumnName("LEGAL_ENTITY_ID");
            b.Property<long?>("RootLinkId").HasColumnType("bigint").HasColumnName("ROOT_LINK_ID");
            b.Property<long?>("ParentLinkId").HasColumnType("bigint").HasColumnName("PARENT_LINK_ID");
            b.Property<string>("RelationBasis").HasMaxLength(500).HasColumnType("nvarchar(500)").HasColumnName("RELATION_BASIS");
            b.Property<string>("SpecialRelationBasis").HasMaxLength(500).HasColumnType("nvarchar(500)").HasColumnName("SPECIAL_RELATION_BASIS");
            b.Property<DateTime?>("DateFrom").HasColumnType("datetime2").HasColumnName("DATE_FROM");
            b.Property<DateTime?>("DateTo").HasColumnType("datetime2").HasColumnName("DATE_TO");
            b.Property<bool?>("IsIdentifiedStaff").HasColumnType("bit").HasColumnName("IS_IDENTIFIED_STAFF");
            b.Property<bool?>("ConnectedWithBank").HasColumnType("bit").HasColumnName("CONNECTED_WITH_BANK");
            b.Property<bool?>("SpecialRelationshipWithBank").HasColumnType("bit").HasColumnName("SPECIAL_RELATIONSHIP_WITH_BANK");
            b.Property<bool?>("SpecialContract").HasColumnType("bit").HasColumnName("SPECIAL_CONTRACT");
            b.Property<bool?>("MalusClawback").HasColumnType("bit").HasColumnName("MALUS_CLAWBACK");
            b.Property<bool?>("DeclarationNoFamilyMembers").HasColumnType("bit").HasColumnName("DECLARATION_NO_FAMILY_MEMBERS");
            b.Property<string>("Status").HasMaxLength(50).HasColumnType("nvarchar(50)").HasColumnName("STATUS");
            b.Property<string>("VerifiedBy").HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("VERIFIED_BY");
            b.Property<DateTime?>("VerifiedAt").HasColumnType("datetime2").HasColumnName("VERIFIED_AT");
            b.Property<DateTime?>("HrExpiryNotifiedFor").HasColumnType("datetime2").HasColumnName("HR_EXPIRY_NOTIFIED_FOR");
            b.Property<bool>("IsActive").HasColumnType("bit").HasColumnName("IS_ACTIVE");
            b.Property<DateTime>("CreatedAt").HasColumnType("datetime2").HasColumnName("CREATED_AT");
            b.Property<string>("CreatedBy").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("CREATED_BY");
            b.Property<DateTime?>("ModifiedAt").IsConcurrencyToken().HasColumnType("datetime2").HasColumnName("MODIFIED_AT");
            b.Property<string>("ModifiedBy").HasMaxLength(100).HasColumnType("nvarchar(100)").HasColumnName("MODIFIED_BY");
            b.HasKey("Id").HasName("PK_RELATED_PARTY_LINKS");
            b.ToTable("RELATED_PARTY_LINKS", "dbo", t =>
            {
                t.HasCheckConstraint("CK_RPL_KIND", "(LINK_KIND=N'PHYSICAL' AND INDIVIDUAL_ID IS NOT NULL AND LEGAL_ENTITY_ID IS NULL AND ROOT_LINK_ID IS NULL) OR (LINK_KIND=N'FAMILY' AND INDIVIDUAL_ID IS NOT NULL AND LEGAL_ENTITY_ID IS NULL AND ROOT_LINK_ID IS NOT NULL) OR (LINK_KIND=N'LEGAL' AND INDIVIDUAL_ID IS NULL AND LEGAL_ENTITY_ID IS NOT NULL AND ROOT_LINK_ID IS NULL AND PARENT_LINK_ID IS NULL AND RELATION_BASIS IS NOT NULL AND DATALENGTH(RELATION_BASIS)<=200)");
                t.HasCheckConstraint("CK_RPL_DATES", "DATE_TO>=DATE_FROM");
                t.HasCheckConstraint("CK_RPL_SELF", "ID<>PARENT_LINK_ID AND ID<>ROOT_LINK_ID");
            });
        });
        model.Entity("RBBH.ConnectedParties.DL.Entities.Registry.RegistryMigrationMap", b =>
        {
            b.Property<string>("SourceTable").IsRequired().HasMaxLength(30).HasColumnType("nvarchar(30)").HasColumnName("SOURCE_TABLE");
            b.Property<long>("SourceId").HasColumnType("bigint").HasColumnName("SOURCE_ID");
            b.Property<long?>("IndividualId").HasColumnType("bigint").HasColumnName("INDIVIDUAL_ID");
            b.Property<long?>("LegalEntityId").HasColumnType("bigint").HasColumnName("LEGAL_ENTITY_ID");
            b.Property<long>("LinkId").HasColumnType("bigint").HasColumnName("LINK_ID");
            b.HasKey("SourceTable", "SourceId").HasName("PK_REGISTRY_MIGRATION_MAP");
            b.HasAlternateKey("LinkId").HasName("UQ_REGISTRY_MIGRATION_LINK");
            b.ToTable("REGISTRY_MIGRATION_MAP", "dbo");
        });
        model.Entity("RBBH.ConnectedParties.DL.Entities.Registry.RelatedPartyLink", b =>
        {
            b.HasOne("RBBH.ConnectedParties.DL.Entities.Registry.Individual", null).WithMany().HasForeignKey("IndividualId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_INDIVIDUAL");
            b.HasOne("RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity", null).WithMany().HasForeignKey("LegalEntityId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_LEGAL");
            b.HasOne("RBBH.ConnectedParties.DL.Entities.Registry.RelatedPartyLink", null).WithMany().HasForeignKey("ParentLinkId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_PARENT");
            b.HasOne("RBBH.ConnectedParties.DL.Entities.Registry.RelatedPartyLink", null).WithMany().HasForeignKey("RootLinkId").OnDelete(DeleteBehavior.NoAction).HasConstraintName("FK_RPL_ROOT");
        });
    }
}
