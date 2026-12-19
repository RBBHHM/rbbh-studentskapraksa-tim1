using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261129150000_ExplicitCodeListAccess")]
public sealed class ExplicitCodeListAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE grantRow
        FROM dbo.ROLE_PERMISSIONS AS grantRow
        INNER JOIN dbo.ROLES AS roleRow ON roleRow.ID = grantRow.ROLE_ID
        INNER JOIN dbo.PERMISSIONS AS permissionRow ON permissionRow.ID = grantRow.PERMISSION_ID
        WHERE roleRow.NAME = 'gost' AND permissionRow.CODE = 'CODE_LISTS_VIEW';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT dbo.ROLE_PERMISSIONS (ROLE_ID, PERMISSION_ID)
        SELECT roleRow.ID, permissionRow.ID
        FROM dbo.ROLES AS roleRow CROSS JOIN dbo.PERMISSIONS AS permissionRow
        WHERE roleRow.NAME = 'gost' AND permissionRow.CODE = 'CODE_LISTS_VIEW'
          AND NOT EXISTS (SELECT 1 FROM dbo.ROLE_PERMISSIONS AS grantRow
                          WHERE grantRow.ROLE_ID = roleRow.ID AND grantRow.PERMISSION_ID = permissionRow.ID);
        """);
}
