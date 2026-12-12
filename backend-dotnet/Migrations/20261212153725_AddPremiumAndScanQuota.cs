using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPremiumAndScanQuota : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PremiumSettings",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    PriceMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    FreeScansPerMonth = table.Column<int>(type: "integer", nullable: false),
                    ProviderPlanCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PremiumSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PremiumSubscriptions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PendingCheckoutReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PendingCheckoutAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PlanCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProviderCustomerCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProviderCustomerId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ProviderSubscriptionCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProviderEmailToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProviderStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    NextPaymentAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PaidThroughUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastSyncedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PremiumSubscriptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScanQuotaGrants",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MonthKey = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    ExtraScans = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    GrantedByUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanQuotaGrants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScanQuotaUses",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ScanId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MonthKey = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: true),
                    UsedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReleasedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScanQuotaUses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionCharges",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SubscriptionId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PlanCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PaidAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PaidThroughUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionCharges", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PremiumSubscriptions_PendingCheckoutReference",
                table: "PremiumSubscriptions",
                column: "PendingCheckoutReference",
                unique: true,
                filter: "\"PendingCheckoutReference\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PremiumSubscriptions_ProviderCustomerCode",
                table: "PremiumSubscriptions",
                column: "ProviderCustomerCode");

            migrationBuilder.CreateIndex(
                name: "IX_PremiumSubscriptions_ProviderCustomerId",
                table: "PremiumSubscriptions",
                column: "ProviderCustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_PremiumSubscriptions_ProviderSubscriptionCode",
                table: "PremiumSubscriptions",
                column: "ProviderSubscriptionCode");

            migrationBuilder.CreateIndex(
                name: "IX_PremiumSubscriptions_UserId",
                table: "PremiumSubscriptions",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScanQuotaGrants_UserId_MonthKey",
                table: "ScanQuotaGrants",
                columns: new[] { "UserId", "MonthKey" });

            migrationBuilder.CreateIndex(
                name: "IX_ScanQuotaUses_ScanId",
                table: "ScanQuotaUses",
                column: "ScanId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScanQuotaUses_UserId_MonthKey_Slot",
                table: "ScanQuotaUses",
                columns: new[] { "UserId", "MonthKey", "Slot" },
                unique: true,
                filter: "\"ReleasedAtUtc\" IS NULL AND \"Slot\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCharges_Reference",
                table: "SubscriptionCharges",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCharges_UserId_PaidAtUtc",
                table: "SubscriptionCharges",
                columns: new[] { "UserId", "PaidAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PremiumSettings");

            migrationBuilder.DropTable(
                name: "PremiumSubscriptions");

            migrationBuilder.DropTable(
                name: "ScanQuotaGrants");

            migrationBuilder.DropTable(
                name: "ScanQuotaUses");

            migrationBuilder.DropTable(
                name: "SubscriptionCharges");
        }
    }
}
