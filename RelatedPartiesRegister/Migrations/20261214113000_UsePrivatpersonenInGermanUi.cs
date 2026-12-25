using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214113000_UsePrivatpersonenInGermanUi")]
public sealed class UsePrivatpersonenInGermanUi : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS');
        UPDATE dbo.CODELIST_VALUES
        SET ID16 = REPLACE(ID16 COLLATE Latin1_General_100_CI_AS, N'Natürliche Personen', N'Privatpersonen'),
            MODIFIED_AT = SYSUTCDATETIME()
        WHERE DEFINITION_ID = @packs AND ID12 = N'DE'
            AND ID13 IN (N'person.title', N'person.subtitle', N'users.role.fl', N'codes.delete.individuals',
                N'guide.physical.title', N'guide.physical.point1', N'guide.physical.point6', N'guide.physical.point8',
                N'audit.area.individuals')
            AND ID16 COLLATE Latin1_General_100_CI_AS LIKE N'%Natürliche Personen%';
        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
