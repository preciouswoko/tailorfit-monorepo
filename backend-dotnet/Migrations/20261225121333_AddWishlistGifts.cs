using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWishlistGifts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsFromWishlistGift",
                table: "Payments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "WishlistGiftId",
                table: "Payments",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WishlistGifts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DesignId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DesignTitle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    PayerName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    PayerEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AuthorizationUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FailureReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FundedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AppliedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RefundedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WishlistGifts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WishlistGifts_CustomerUserId_DesignId_Status",
                table: "WishlistGifts",
                columns: new[] { "CustomerUserId", "DesignId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_WishlistGifts_Reference",
                table: "WishlistGifts",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WishlistGifts_Status_ExpiresAtUtc",
                table: "WishlistGifts",
                columns: new[] { "Status", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WishlistGifts");

            migrationBuilder.DropColumn(
                name: "IsFromWishlistGift",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "WishlistGiftId",
                table: "Payments");
        }
    }
}
