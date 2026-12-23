using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddVouchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ChargeDiscountMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ChargeDiscountPaidByTailor",
                table: "Orders",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ChargeDiscountTaxMinor",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChargeVoucherCode",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChargeVoucherId",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            // The checkout snapshot is an optional owned type: EF reads it as missing when a required column is null, so
            // orders that already have one get "no discount" instead of losing their charges.
            migrationBuilder.Sql(
                """
                UPDATE "Orders"
                SET "ChargeDiscountMinor" = 0, "ChargeDiscountTaxMinor" = 0, "ChargeDiscountPaidByTailor" = FALSE
                WHERE "ChargeTotalMinor" IS NOT NULL;
                """);

            migrationBuilder.CreateTable(
                name: "Vouchers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PercentBps = table.Column<int>(type: "integer", nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: true),
                    MaxDiscountMinor = table.Column<long>(type: "bigint", nullable: true),
                    TailorId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    TailorUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    MinOrderMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    StartsAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MaxUses = table.Column<int>(type: "integer", nullable: true),
                    Remaining = table.Column<int>(type: "integer", nullable: true),
                    MaxUsesPerCustomer = table.Column<int>(type: "integer", nullable: false),
                    Listed = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StoppedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StoppedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    StopReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vouchers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SavedVouchers",
                columns: table => new
                {
                    VoucherId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SavedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedVouchers", x => new { x.CustomerUserId, x.VoucherId });
                    table.ForeignKey(
                        name: "FK_SavedVouchers_Vouchers_VoucherId",
                        column: x => x.VoucherId,
                        principalTable: "Vouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VoucherUses",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    VoucherId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    DiscountMinor = table.Column<long>(type: "bigint", nullable: false),
                    UsedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoucherUses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VoucherUses_Vouchers_VoucherId",
                        column: x => x.VoucherId,
                        principalTable: "Vouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SavedVouchers_VoucherId",
                table: "SavedVouchers",
                column: "VoucherId");

            migrationBuilder.CreateIndex(
                name: "IX_Vouchers_Code",
                table: "Vouchers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vouchers_TailorUserId",
                table: "Vouchers",
                column: "TailorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_VoucherUses_OrderId",
                table: "VoucherUses",
                column: "OrderId",
                unique: true,
                filter: "\"ReleasedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VoucherUses_VoucherId_CustomerUserId_Slot",
                table: "VoucherUses",
                columns: new[] { "VoucherId", "CustomerUserId", "Slot" },
                unique: true,
                filter: "\"ReleasedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SavedVouchers");

            migrationBuilder.DropTable(
                name: "VoucherUses");

            migrationBuilder.DropTable(
                name: "Vouchers");

            migrationBuilder.DropColumn(
                name: "ChargeDiscountMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeDiscountPaidByTailor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeDiscountTaxMinor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeVoucherCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChargeVoucherId",
                table: "Orders");
        }
    }
}
