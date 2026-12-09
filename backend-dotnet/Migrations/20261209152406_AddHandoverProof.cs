using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddHandoverProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DropoffCode",
                table: "DeliveryLegs",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "DropoffCodeFailures",
                table: "DeliveryLegs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DroppedOffAtUtc",
                table: "DeliveryLegs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HandoverLockedUntilUtc",
                table: "DeliveryLegs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrderMoveDue",
                table: "DeliveryLegs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PickedUpAtUtc",
                table: "DeliveryLegs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupCode",
                table: "DeliveryLegs",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "PickupCodeFailures",
                table: "DeliveryLegs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Trips planned before handover codes existed get their own random codes (different from each other).
            migrationBuilder.Sql("""
                UPDATE "DeliveryLegs" SET "PickupCode" = lpad(floor(random() * 10000)::int::text, 4, '0');
                UPDATE "DeliveryLegs" SET "DropoffCode" = lpad(((("PickupCode")::int + 1 + floor(random() * 9999)::int) % 10000)::text, 4, '0');
                """);

            migrationBuilder.CreateTable(
                name: "DeliveryLegHandovers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LegId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RiderUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PhotoObjectKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryLegHandovers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryLegHandovers_DeliveryLegs_LegId",
                        column: x => x.LegId,
                        principalTable: "DeliveryLegs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegs_OrderMoveDue",
                table: "DeliveryLegs",
                column: "OrderMoveDue",
                filter: "\"OrderMoveDue\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegHandovers_LegId_Stage",
                table: "DeliveryLegHandovers",
                columns: new[] { "LegId", "Stage" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeliveryLegHandovers");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegs_OrderMoveDue",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "DropoffCode",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "DropoffCodeFailures",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "DroppedOffAtUtc",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "HandoverLockedUntilUtc",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "OrderMoveDue",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "PickedUpAtUtc",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "PickupCode",
                table: "DeliveryLegs");

            migrationBuilder.DropColumn(
                name: "PickupCodeFailures",
                table: "DeliveryLegs");
        }
    }
}
