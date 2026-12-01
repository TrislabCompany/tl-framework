using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trislab.Modules.Identity.Migrations;

/// <inheritdoc />
public partial class _20261201192724_AddUsedSsoTokens : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "UsedSsoTokens",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ExpiresOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UsedSsoTokens", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_UsedSsoTokens_ExpiresOnUtc",
            schema: "identity",
            table: "UsedSsoTokens",
            column: "ExpiresOnUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UsedSsoTokens",
            schema: "identity");
    }
}
