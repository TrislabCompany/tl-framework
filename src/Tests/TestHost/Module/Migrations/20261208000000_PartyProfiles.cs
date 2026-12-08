using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TestHost.Migrations;

/// <summary>The profile a test module keeps for a party, keyed by PartyId and tenant-stamped like every table.</summary>
[DbContext(typeof(TestDbContext))]
[Migration("20261208000000_PartyProfiles")]
internal sealed class PartyProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.CreateTable(
            name: "PartyProfiles",
            schema: "testhost",
            columns: table => new
            {
                PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                Nickname = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_PartyProfiles", x => x.PartyId));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.DropTable(name: "PartyProfiles", schema: "testhost");
    }
}
