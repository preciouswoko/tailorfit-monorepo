using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDataRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PhotosDeletedAtUtc",
                table: "ScanJobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExpiredAtUtc",
                table: "DesignIdeas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UsedAtUtc",
                table: "DesignIdeas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScanJobs_PhotosToDelete",
                table: "ScanJobs",
                column: "CreatedAtUtc",
                filter: "\"PhotosDeletedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DesignIdeas_CreatedAtUtc",
                table: "DesignIdeas",
                column: "CreatedAtUtc",
                filter: "\"UsedAtUtc\" IS NULL");

            // Ideas an order or custom request already copied keep their pictures: the retention sweep only deletes unused ones.
            migrationBuilder.Sql("""
                UPDATE "DesignIdeas" AS i SET "UsedAtUtc" = now()
                WHERE i."UsedAtUtc" IS NULL AND (
                    EXISTS (SELECT 1 FROM "Orders" AS o WHERE o."DesignSpec" ->> 'ideaId' = i."Id")
                    OR EXISTS (SELECT 1 FROM "CustomRequests" AS r WHERE r."DesignSpec" ->> 'ideaId' = i."Id"));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScanJobs_PhotosToDelete",
                table: "ScanJobs");

            migrationBuilder.DropIndex(
                name: "IX_DesignIdeas_CreatedAtUtc",
                table: "DesignIdeas");

            migrationBuilder.DropColumn(
                name: "PhotosDeletedAtUtc",
                table: "ScanJobs");

            migrationBuilder.DropColumn(
                name: "ExpiredAtUtc",
                table: "DesignIdeas");

            migrationBuilder.DropColumn(
                name: "UsedAtUtc",
                table: "DesignIdeas");
        }
    }
}
