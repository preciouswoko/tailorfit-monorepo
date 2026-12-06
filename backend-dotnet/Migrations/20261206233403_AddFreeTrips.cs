using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFreeTrips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DlvDeliveryFreeTrip",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryRiderBasisMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DlvPickupFreeTrip",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvPickupRiderBasisMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FreeTripsPerMonth",
                table: "DeliverySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Orders placed before free trips paid the rider from what the customer paid for each trip.
            migrationBuilder.Sql(
                """
                UPDATE "Orders" SET
                    "DlvDeliveryRiderBasisMinor" = "DlvDeliveryBaseMinor" + "DlvDeliveryDistanceFeeMinor" + "DlvDeliveryHandlingMinor"
                        + "DlvDeliveryExpressMinor" + "DlvDeliveryLongDistanceMinor",
                    "DlvPickupRiderBasisMinor" = "DlvPickupBaseMinor" + "DlvPickupDistanceFeeMinor" + "DlvPickupHandlingMinor"
                        + "DlvPickupLongDistanceMinor"
                WHERE "DlvMethod" IS NOT NULL;
                """);

            migrationBuilder.CreateTable(
                name: "FreeTripGrants",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Trips = table.Column<int>(type: "integer", nullable: false),
                    Remaining = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    GrantedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RevokeReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreeTripGrants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FreeTripUses",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TripKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    GrantId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    MonthKey = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    MonthlySlot = table.Column<int>(type: "integer", nullable: true),
                    UsedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreeTripUses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FreeTripGrants_CustomerUserId_GrantedAtUtc",
                table: "FreeTripGrants",
                columns: new[] { "CustomerUserId", "GrantedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FreeTripUses_CustomerUserId_MonthKey_MonthlySlot",
                table: "FreeTripUses",
                columns: new[] { "CustomerUserId", "MonthKey", "MonthlySlot" },
                unique: true,
                filter: "\"ReleasedAtUtc\" IS NULL AND \"MonthlySlot\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FreeTripUses_OrderId_TripKind",
                table: "FreeTripUses",
                columns: new[] { "OrderId", "TripKind" },
                unique: true,
                filter: "\"ReleasedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FreeTripGrants");

            migrationBuilder.DropTable(
                name: "FreeTripUses");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryFreeTrip",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryRiderBasisMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupFreeTrip",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupRiderBasisMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "FreeTripsPerMonth",
                table: "DeliverySettings");
        }
    }
}
