using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ChargeDeliveryExtrasMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            // Orders placed before the extras buffer existed held none.
            migrationBuilder.Sql("UPDATE \"Orders\" SET \"ChargeDeliveryExtrasMinor\" = 0 WHERE \"ChargeTotalMinor\" IS NOT NULL;");

            migrationBuilder.AddColumn<double>(
                name: "DeliveryLatitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DeliveryLongitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryBaseMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryDistanceFeeMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryDistanceMeters",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DlvDeliveryDurationSeconds",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryExpressMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryHandlingMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvDeliveryLongDistanceMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DlvExpress",
                table: "Orders",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DlvFixedFeeRuleId",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DlvHasMaterialPickupTrip",
                table: "Orders",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DlvMethod",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvPickupBaseMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvPickupDistanceFeeMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvPickupDistanceMeters",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DlvPickupDurationSeconds",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvPickupHandlingMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DlvPickupLongDistanceMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DlvTailorLatitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DlvTailorLongitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DlvTariffId",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLatitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLongitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeliverySettings",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ExtrasBufferEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliverySettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryTariffs",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CityKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    BaseFeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    PerKmMinor = table.Column<long>(type: "bigint", nullable: false),
                    HandlingFeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    ExpressFeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    LongDistanceFromKm = table.Column<int>(type: "integer", nullable: true),
                    LongDistanceFeeMinor = table.Column<long>(type: "bigint", nullable: false),
                    ExtrasBufferMinor = table.Column<long>(type: "bigint", nullable: false),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RetiredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetiredByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    RetiredReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryTariffs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryTariffs_CountryCode_CityKey",
                table: "DeliveryTariffs",
                columns: new[] { "CountryCode", "CityKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeliverySettings");

            migrationBuilder.DropTable(
                name: "DeliveryTariffs");

            migrationBuilder.DropColumn(
                name: "ChargeDeliveryExtrasMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryLatitude",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryLongitude",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryBaseMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryDistanceFeeMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryDistanceMeters",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryDurationSeconds",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryExpressMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryHandlingMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvDeliveryLongDistanceMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvExpress",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvFixedFeeRuleId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvHasMaterialPickupTrip",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvMethod",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupBaseMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupDistanceFeeMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupDistanceMeters",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupDurationSeconds",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupHandlingMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvPickupLongDistanceMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvTailorLatitude",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvTailorLongitude",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DlvTariffId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupLatitude",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupLongitude",
                table: "Orders");
        }
    }
}
