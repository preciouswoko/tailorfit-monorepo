using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPlacement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeliveryCity",
                table: "Orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryCountryCode",
                table: "Orders",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryDirections",
                table: "Orders",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryLine",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryPhoneNumber",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryPostalCode",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryRegion",
                table: "Orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MeasurementSetId",
                table: "Orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MeasurementVersionId",
                table: "Orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "Orders",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupCity",
                table: "Orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupCountryCode",
                table: "Orders",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupDirections",
                table: "Orders",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupLine",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupPhoneNumber",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupPostalCode",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupRegion",
                table: "Orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingCommissionBps",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PricingCommissionRuleId",
                table: "Orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PricingResolvedAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingRiderCommissionBps",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PricingRiderCommissionRuleId",
                table: "Orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PricingRiderFeePerLegMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PricingRiderFeeRuleId",
                table: "Orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingRiderShareBps",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingTailorShareBps",
                table: "Orders",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeliveryCity",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryCountryCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryDirections",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryLine",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryPhoneNumber",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryPostalCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryRegion",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "MeasurementSetId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "MeasurementVersionId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupCity",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupCountryCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupDirections",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupLine",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupPhoneNumber",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupPostalCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PickupRegion",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingCommissionBps",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingCommissionRuleId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingResolvedAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingRiderCommissionBps",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingRiderCommissionRuleId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingRiderFeePerLegMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingRiderFeeRuleId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingRiderShareBps",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingTailorShareBps",
                table: "Orders");
        }
    }
}
