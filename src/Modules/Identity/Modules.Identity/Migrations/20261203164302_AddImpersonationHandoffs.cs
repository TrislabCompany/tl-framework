using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trislab.Modules.Identity.Migrations;

/// <inheritdoc />
public partial class _20261203164302_AddImpersonationHandoffs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ImpersonationHandoffs",
            schema: "identity",
            columns: table => new
            {
                Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                GrantJti = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                App = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                IssuedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UsedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImpersonationHandoffs", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationHandoffs_ExpiresAtUtc",
            schema: "identity",
            table: "ImpersonationHandoffs",
            column: "ExpiresAtUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ImpersonationHandoffs",
            schema: "identity");
    }
}
