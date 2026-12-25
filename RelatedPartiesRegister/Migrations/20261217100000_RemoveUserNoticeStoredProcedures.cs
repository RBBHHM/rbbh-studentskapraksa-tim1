using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261217100000_RemoveUserNoticeStoredProcedures")]
public sealed class RemoveUserNoticeStoredProcedures : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        UserNoticeRoleTriggers.Install(migrationBuilder);
        migrationBuilder.Sql("""
            DROP PROCEDURE IF EXISTS dbo.StageUserLifecycleNotices;
            DROP PROCEDURE IF EXISTS dbo.CaptureUserRoleNotices;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The database policy prohibits recreating stored procedures.");
}
