using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMeasurementSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeasurementSets",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    OwnerUserId = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CurrentVersionNumber = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasurementSets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MeasurementVersions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    MeasurementSetId = table.Column<string>(type: "text", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsEstimate = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "text", nullable: false),
                    ScanId = table.Column<string>(type: "text", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Values_AnkleCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_BackLengthCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_BicepCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_ChestCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_HeightCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_HipsCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_InseamCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_KneeCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_NeckCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_OutseamCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_ShoulderCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_SleeveCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_ThighCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_TopLengthCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_WaistCm = table.Column<double>(type: "double precision", nullable: true),
                    Values_WristCm = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasurementVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeasurementVersions_MeasurementSets_MeasurementSetId",
                        column: x => x.MeasurementSetId,
                        principalTable: "MeasurementSets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementSets_OwnerUserId",
                table: "MeasurementSets",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_MeasurementVersions_MeasurementSetId_Number",
                table: "MeasurementVersions",
                columns: new[] { "MeasurementSetId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeasurementVersions");

            migrationBuilder.DropTable(
                name: "MeasurementSets");
        }
    }
}
