using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddHandoverPhotoRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PhotoDeletedAtUtc",
                table: "DeliveryLegHandovers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLegHandovers_Photos",
                table: "DeliveryLegHandovers",
                column: "RecordedAtUtc",
                filter: "\"PhotoObjectKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeliveryLegHandovers_Photos",
                table: "DeliveryLegHandovers");

            migrationBuilder.DropColumn(
                name: "PhotoDeletedAtUtc",
                table: "DeliveryLegHandovers");
        }
    }
}
