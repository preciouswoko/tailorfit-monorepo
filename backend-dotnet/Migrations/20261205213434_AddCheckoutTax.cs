using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCheckoutTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomerServiceFeeBps",
                table: "PricingRules",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxAccount",
                table: "Payments",
                type: "character varying(48)",
                maxLength: 48,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TaxMinor",
                table: "Payments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "ChargeDeliveryFeeMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ChargeDeliveryLegs",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeDeliveryTaxMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeGarmentMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeGarmentTaxMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeServiceFeeMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeServiceFeeTaxMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChargeTaxCountryCode",
                table: "Orders",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeTaxMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChargeTaxName",
                table: "Orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ChargeTaxRateBps",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChargeTaxRuleId",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeTotalMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingServiceFeeBps",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PricingServiceFeeRuleId",
                table: "Orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TaxRules",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Name = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RateBps = table.Column<int>(type: "integer", nullable: false),
                    AppliesToGarment = table.Column<bool>(type: "boolean", nullable: false),
                    AppliesToDelivery = table.Column<bool>(type: "boolean", nullable: false),
                    AppliesToServiceFee = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_TaxRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaxRules_CountryCode",
                table: "TaxRules",
                column: "CountryCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaxRules");

            migrationBuilder.DropColumn(
                name: "CustomerServiceFeeBps",
                table: "PricingRules");

            migrationBuilder.DropColumn(
                name: "TaxAccount",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "TaxMinor",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ChargeDeliveryFeeMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeDeliveryLegs",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeDeliveryTaxMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeGarmentMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeGarmentTaxMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeServiceFeeMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeServiceFeeTaxMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeTaxCountryCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeTaxMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeTaxName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeTaxRateBps",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeTaxRuleId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeTotalMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingServiceFeeBps",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PricingServiceFeeRuleId",
                table: "Orders");
        }
    }
}
