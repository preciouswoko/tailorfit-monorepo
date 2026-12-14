using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFamilyMeasurementProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TargetName",
                table: "ScanJobs",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetRelationship",
                table: "ScanJobs",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetSetId",
                table: "ScanJobs",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Relationship",
                table: "MeasurementSets",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Self");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TargetName",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "TargetRelationship",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "TargetSetId",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "Relationship",
                table: "MeasurementSets");
        }
    }
}
