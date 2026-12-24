using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderFlowSafeguards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegHandovers_LegId_Stage",
                table: "DeliveryLegHandovers");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FabricReturnClosedAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FabricReturnCollectedAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FabricReturnDueAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FabricReturnHeldBackAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FinishedLate",
                table: "Orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RemakeDueDate",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RemindersSent",
                table: "Orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RiderUserId",
                table: "OrderEvents",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoodsWithRiderId",
                table: "DeliveryLegs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoodsWithRiderUserId",
                table: "DeliveryLegs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StalledAlertAtUtc",
                table: "DeliveryLegs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferCode",
                table: "DeliveryLegs",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TransferCodeFailures",
                table: "DeliveryLegs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "FromRiderUserId",
                table: "DeliveryLegHandovers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderPhotos",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TakenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderPhotos_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TailorDebtReminders",
                columns: table => new
                {
                    TailorUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastSentAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TailorDebtReminders", x => x.TailorUserId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_FabricReturns",
                table: "Orders",
                column: "FabricReturnDueAtUtc",
                filter: "\"FabricReturnDueAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_GoodsWithRiderUserId",
                table: "DeliveryLegs",
                column: "GoodsWithRiderUserId",
                filter: "\"GoodsWithRiderUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegHandovers_LegId_Stage",
                table: "DeliveryLegHandovers",
                columns: new[] { "LegId", "Stage" },
                unique: true,
                filter: "\"Stage\" <> 'Transfer'");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPhotos_OrderId",
                table: "OrderPhotos",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPhotos_Stored",
                table: "OrderPhotos",
                column: "TakenAtUtc",
                filter: "\"ObjectKey\" IS NOT NULL");

            // Remakes already being sewn get the full time from today; before this they had no date at all.
            migrationBuilder.Sql("""
                UPDATE "Orders" SET "RemakeDueDate" = (now() AT TIME ZONE 'UTC')::date + 7
                WHERE "RemakeCount" > 0 AND "Status" IN ('Cutting', 'Sewing', 'FittingQC');
                """);

            // Tailors who already owe a completion date get the full three days from today, with the reminder first. Without
            // this, old orders would become cancellable at the tailor's cost on the first run, with no warning.
            migrationBuilder.Sql("""
                UPDATE "Orders" SET "UpdatedAtUtc" = now() WHERE "Status" IN ('Paid', 'MaterialReceived');
                """);

            // Name the rider on handovers recorded before the order kept it: the latest handover on the order's trips up to
            // that moment is the one that moved it.
            migrationBuilder.Sql("""
                UPDATE "OrderEvents" e SET "RiderUserId" = (
                    SELECT h."RiderUserId" FROM "DeliveryLegHandovers" h
                    JOIN "DeliveryLegs" l ON l."Id" = h."LegId"
                    WHERE l."OrderId" = e."OrderId" AND h."RecordedAtUtc" <= e."OccurredAtUtc"
                    ORDER BY h."RecordedAtUtc" DESC LIMIT 1)
                WHERE e."Actor" = 'System' AND e."Reason" = 'Rider handover recorded in the app.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderPhotos");

            migrationBuilder.DropTable(
                name: "TailorDebtReminders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_FabricReturns",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegs_GoodsWithRiderUserId",
                table: "DeliveryLegs");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegHandovers_LegId_Stage",
                table: "DeliveryLegHandovers");

            migrationBuilder.DropColumn(
                name: "FabricReturnClosedAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "FabricReturnCollectedAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "FabricReturnDueAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "FabricReturnHeldBackAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "FinishedLate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RemakeDueDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RemindersSent",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RiderUserId",
                table: "OrderEvents");

            migrationBuilder.DropColumn(
                name: "GoodsWithRiderId",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "GoodsWithRiderUserId",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "StalledAlertAtUtc",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "TransferCode",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "TransferCodeFailures",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "FromRiderUserId",
                table: "DeliveryLegHandovers");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegHandovers_LegId_Stage",
                table: "DeliveryLegHandovers",
                columns: new[] { "LegId", "Stage" },
                unique: true);
        }
    }
}
