using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class FixAuditConstraintsAndConcurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeviceTokens_UserId_FcmToken",
                table: "DeviceTokens");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegs_OrderId_Kind",
                table: "DeliveryLegs");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "SupportTickets",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "ScanJobs",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                table: "BlacklistEntries",
                type: "character varying(254)",
                maxLength: 254,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120);

            migrationBuilder.Sql(
                """
                DELETE FROM "DeviceTokens" a
                USING "DeviceTokens" b
                WHERE a."FcmToken" = b."FcmToken"
                  AND (a."UpdatedAtUtc" < b."UpdatedAtUtc" OR (a."UpdatedAtUtc" = b."UpdatedAtUtc" AND a."Id" < b."Id"));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceTokens_FcmToken",
                table: "DeviceTokens",
                column: "FcmToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceTokens_UserId",
                table: "DeviceTokens",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_OrderId_Kind",
                table: "DeliveryLegs",
                columns: new[] { "OrderId", "Kind" },
                unique: true,
                filter: "\"Status\" NOT IN ('Cancelled', 'Completed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeviceTokens_FcmToken",
                table: "DeviceTokens");

            migrationBuilder.DropIndex(
                name: "IX_DeviceTokens_UserId",
                table: "DeviceTokens");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegs_OrderId_Kind",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "SupportTickets");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "ScanJobs");

            migrationBuilder.AlterColumn<string>(
                name: "Value",
                table: "BlacklistEntries",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(254)",
                oldMaxLength: 254);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceTokens_UserId_FcmToken",
                table: "DeviceTokens",
                columns: new[] { "UserId", "FcmToken" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_OrderId_Kind",
                table: "DeliveryLegs",
                columns: new[] { "OrderId", "Kind" },
                unique: true,
                filter: "\"Status\" <> 'Cancelled'");
        }
    }
}
