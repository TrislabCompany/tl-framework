using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trislab.Modules.Parties.Migrations;

/// <inheritdoc />
public partial class Baseline : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "parties");

        migrationBuilder.CreateTable(
            name: "Parties",
            schema: "parties",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                EmailKey = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                TaxNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                TaxNumberKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                AddressLine = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                PostalCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                Language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                OrganizationId = table.Column<Guid>(type: "uuid", nullable: true),
                Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                LegalBasisNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                MarketingStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                MarketingStatusSetOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                MarketingStatusSetBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                DoNotContact = table.Column<bool>(type: "boolean", nullable: false),
                DoNotContactOnUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                DoNotContactReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                DeletedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DeletedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                TenantId = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Parties", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Parties_EmailKey",
            schema: "parties",
            table: "Parties",
            column: "EmailKey");

        migrationBuilder.CreateIndex(
            name: "IX_Parties_Name",
            schema: "parties",
            table: "Parties",
            column: "Name");

        migrationBuilder.CreateIndex(
            name: "IX_Parties_OrganizationId",
            schema: "parties",
            table: "Parties",
            column: "OrganizationId");

        migrationBuilder.CreateIndex(
            name: "IX_Parties_TaxNumberKey",
            schema: "parties",
            table: "Parties",
            column: "TaxNumberKey");

        migrationBuilder.CreateIndex(
            name: "IX_Parties_UserId",
            schema: "parties",
            table: "Parties",
            columns: new[] { "UserId", "TenantId" },
            unique: true,
            filter: "\"UserId\" IS NOT NULL AND \"IsDeleted\" = false");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Parties",
            schema: "parties");
    }
}
