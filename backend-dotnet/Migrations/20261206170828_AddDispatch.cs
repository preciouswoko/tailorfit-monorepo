using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeliveryLegs",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FromLatitude = table.Column<double>(type: "double precision", nullable: false),
                    FromLongitude = table.Column<double>(type: "double precision", nullable: false),
                    FromArea = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ToLatitude = table.Column<double>(type: "double precision", nullable: false),
                    ToLongitude = table.Column<double>(type: "double precision", nullable: false),
                    ToArea = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DistanceMeters = table.Column<long>(type: "bigint", nullable: false),
                    FeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    RiderShareBps = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    RiderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RiderUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RiderPayMinor = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AssignedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NextSearchAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EmptySearches = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryLegs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryLegOffers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LegId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RiderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RiderUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OfferedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryLegOffers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryLegOffers_DeliveryLegs_LegId",
                        column: x => x.LegId,
                        principalTable: "DeliveryLegs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegOffers_LegId",
                table: "DeliveryLegOffers",
                column: "LegId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegOffers_RiderId_Status",
                table: "DeliveryLegOffers",
                columns: new[] { "RiderId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegOffers_RiderUserId_Status",
                table: "DeliveryLegOffers",
                columns: new[] { "RiderUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegOffers_Status_ExpiresAtUtc",
                table: "DeliveryLegOffers",
                columns: new[] { "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_OrderId_Kind",
                table: "DeliveryLegs",
                columns: new[] { "OrderId", "Kind" },
                unique: true,
                filter: "\"Status\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_RiderUserId_Status",
                table: "DeliveryLegs",
                columns: new[] { "RiderUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_Status_NextSearchAtUtc",
                table: "DeliveryLegs",
                columns: new[] { "Status", "NextSearchAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeliveryLegOffers");

            migrationBuilder.DropTable(
                name: "DeliveryLegs");
        }
    }
}
