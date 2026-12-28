using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261130013000_NormalizeEmptyUserNoticeRoleSets")]
public sealed class NormalizeEmptyUserNoticeRoleSets : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        UserNoticeRoleTriggers.Install(migrationBuilder);
    }

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
