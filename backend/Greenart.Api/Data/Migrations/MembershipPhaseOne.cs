using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Greenart.Api.Data.Migrations;

[DbContext(typeof(GreenartDbContext))]
[Migration("20261215000010_MembershipPhaseOne")]
public sealed class MembershipPhaseOne : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var script = new StreamReader(typeof(MembershipPhaseOne).Assembly.GetManifestResourceStream("010_memberships.sql")!);
        migrationBuilder.Sql(script.ReadToEnd().Trim()["BEGIN;".Length..^"COMMIT;".Length]);
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Membership history must be preserved.");
}
