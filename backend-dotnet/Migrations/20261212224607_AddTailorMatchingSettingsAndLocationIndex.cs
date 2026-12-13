using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTailorMatchingSettingsAndLocationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TailorMatchingSettings",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DistanceWeight = table.Column<int>(type: "integer", nullable: false),
                    RatingWeight = table.Column<int>(type: "integer", nullable: false),
                    PriceWeight = table.Column<int>(type: "integer", nullable: false),
                    LeadTimeWeight = table.Column<int>(type: "integer", nullable: false),
                    StartRadiusKm = table.Column<int>(type: "integer", nullable: false),
                    MaxRadiusKm = table.Column<int>(type: "integer", nullable: false),
                    MinResults = table.Column<int>(type: "integer", nullable: false),
                    MaxLeadTimeDays = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TailorMatchingSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TailorProfiles_Status_Latitude_Longitude",
                table: "TailorProfiles",
                columns: new[] { "Status", "Latitude", "Longitude" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TailorMatchingSettings");

            migrationBuilder.DropIndex(
                name: "IX_TailorProfiles_Status_Latitude_Longitude",
                table: "TailorProfiles");
        }
    }
}
