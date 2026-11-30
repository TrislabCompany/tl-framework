using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trislab.Modules.Translations.Migrations;

/// <inheritdoc />
public partial class Baseline : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "translations");

        migrationBuilder.CreateTable(
            name: "Overrides",
            schema: "translations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Culture = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Namespace = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Value = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Overrides", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "UX_Overrides_Culture_Namespace_Key",
            schema: "translations",
            table: "Overrides",
            columns: new[] { "Culture", "Namespace", "Key" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Overrides",
            schema: "translations");
    }
}
