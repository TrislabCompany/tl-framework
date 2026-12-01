using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trislab.Modules.Identity.Migrations;

/// <inheritdoc />
public partial class _20261201220955_AddTenantSignInPolicy : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SignInMethod",
            schema: "identity",
            table: "UserSessions",
            type: "character varying(80)",
            maxLength: 80,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "TenantSignInPolicies",
            schema: "identity",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                RequiredSsoProvider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                UpdatedOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantSignInPolicies", x => x.TenantId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TenantSignInPolicies",
            schema: "identity");

        migrationBuilder.DropColumn(
            name: "SignInMethod",
            schema: "identity",
            table: "UserSessions");
    }
}
