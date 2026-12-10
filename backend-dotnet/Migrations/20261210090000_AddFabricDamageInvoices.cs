using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFabricDamageInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FabricDamageInvoices",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PayeeRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TripId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    PaidMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AgreementVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AgreementAcceptedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IssuedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IssuedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PaymentReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SettledByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SettledAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WaiveReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FabricDamageInvoices", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FabricDamageInvoices_OrderId_UserId",
                table: "FabricDamageInvoices",
                columns: new[] { "OrderId", "UserId" },
                unique: true,
                filter: "\"Status\" <> 'Waived'");

            migrationBuilder.CreateIndex(
                name: "IX_FabricDamageInvoices_Status_IssuedAtUtc",
                table: "FabricDamageInvoices",
                columns: new[] { "Status", "IssuedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FabricDamageInvoices_UserId_IssuedAtUtc",
                table: "FabricDamageInvoices",
                columns: new[] { "UserId", "IssuedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FabricDamageInvoices");
        }
    }
}
