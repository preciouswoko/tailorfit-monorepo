using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReworkAndExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CancelledForLateTailor",
                table: "Orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveredAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExtensionAnsweredAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExtensionPreviousDate",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionReason",
                table: "Orders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExtensionRequestedAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExtensionRequestedDate",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionStatus",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LateSinceUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "OriginalCompletionDate",
                table: "Orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RemakeCount",
                table: "Orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "AwaitingCustomer",
                table: "DeliveryLegs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ChargeTailor",
                table: "DeliveryLegs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CustomerUnavailableAtUtc",
                table: "DeliveryLegs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReturningToTailor",
                table: "DeliveryLegs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Existing orders: the date promised so far is the original one, and delivered orders keep their delivery time
            // so the 3-day remake window applies to them too.
            migrationBuilder.Sql("""UPDATE "Orders" SET "OriginalCompletionDate" = "CompletionDate" WHERE "CompletionDate" IS NOT NULL;""");
            migrationBuilder.Sql("""
                UPDATE "Orders" o SET "DeliveredAtUtc" = d.at
                FROM (SELECT "OrderId", MAX("OccurredAtUtc") AS at FROM "OrderEvents" WHERE "ToStatus" = 'Delivered' GROUP BY "OrderId") d
                WHERE d."OrderId" = o."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status_CompletionDate",
                table: "Orders",
                columns: new[] { "Status", "CompletionDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_Status_CompletionDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CancelledForLateTailor",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveredAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExtensionAnsweredAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExtensionPreviousDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExtensionReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExtensionRequestedAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExtensionRequestedDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ExtensionStatus",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "LateSinceUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "OriginalCompletionDate",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RemakeCount",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "AwaitingCustomer",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "ChargeTailor",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "CustomerUnavailableAtUtc",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "ReturningToTailor",
                table: "DeliveryLegs");
        }
    }
}
