using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddGenderAndOrderDesignPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Gender",
                table: "Users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetGender",
                table: "ScanJobs",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "DesignPhotoObjectKeys",
                table: "Orders",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            // Orders already placed get their design's current photos, so tailors see them on open orders too.
            migrationBuilder.Sql(
                """
                UPDATE "Orders" AS o
                SET "DesignPhotoObjectKeys" = p.keys
                FROM (
                    SELECT "DesignId", array_agg("ObjectKey"::text ORDER BY "CreatedAtUtc") AS keys
                    FROM "DesignPhotos"
                    GROUP BY "DesignId"
                ) AS p
                WHERE o."DesignId" = p."DesignId";
                """);

            migrationBuilder.AddColumn<string>(
                name: "Gender",
                table: "MeasurementSets",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Gender",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TargetGender",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "DesignPhotoObjectKeys",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Gender",
                table: "MeasurementSets");
        }
    }
}
