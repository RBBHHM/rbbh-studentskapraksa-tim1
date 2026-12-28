using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214104000_ProtectRegistryRelationshipIntegrity")]
public sealed class ProtectRegistryRelationshipIntegrity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.RELATED_PERSONS WHERE RELATED_TO_PERSON_ID = ID)
                THROW 51013, 'RELATED_PERSONS contains a self-referencing relationship.', 1;
            IF EXISTS (SELECT 1 FROM dbo.FAMILY_MEMBERS WHERE PARENT_FAMILY_MEMBER_ID = ID)
                THROW 51014, 'FAMILY_MEMBERS contains a self-referencing parent.', 1;
            """);

        migrationBuilder.AddCheckConstraint("CK_RELATED_PERSONS_NoSelfRelationship",
            "RELATED_PERSONS", "[RELATED_TO_PERSON_ID] <> [ID]");
        migrationBuilder.AddCheckConstraint("CK_FAMILY_MEMBERS_NoSelfParent",
            "FAMILY_MEMBERS", "[PARENT_FAMILY_MEMBER_ID] <> [ID]");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_FAMILY_MEMBERS_NoSelfParent", "FAMILY_MEMBERS");
        migrationBuilder.DropCheckConstraint("CK_RELATED_PERSONS_NoSelfRelationship", "RELATED_PERSONS");
    }
}
