using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddScanConsistency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ComparedScanId",
                table: "ScanJobs",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsistencyScore",
                table: "ScanJobs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecordedSetId",
                table: "ScanJobs",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetakeReasons",
                table: "ScanJobs",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RetakeRecommended",
                table: "ScanJobs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_ScanJobs_RecordedSetId_CompletedAtUtc",
                table: "ScanJobs",
                columns: new[] { "RecordedSetId", "CompletedAtUtc" });

            // Earlier completed scans become the baseline for the next scan of the same set.
            migrationBuilder.Sql("""
                UPDATE "ScanJobs" s
                SET "RecordedSetId" = v."MeasurementSetId"
                FROM "MeasurementVersions" v
                WHERE v."ScanId" = s."Id" AND s."Status" = 'Completed';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScanJobs_RecordedSetId_CompletedAtUtc",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "ComparedScanId",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "ConsistencyScore",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "RecordedSetId",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "RetakeReasons",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "RetakeRecommended",
                table: "ScanJobs");
        }
    }
}
