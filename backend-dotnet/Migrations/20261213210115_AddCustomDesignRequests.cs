using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomDesignRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CustomQuoteId",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomRequestId",
                table: "Orders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomRequests",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    HasMaterial = table.Column<bool>(type: "boolean", nullable: false),
                    NeededBy = table.Column<DateOnly>(type: "date", nullable: true),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    City = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SelectedQuoteId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    OrderId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomRequestMatches",
                columns: table => new
                {
                    CustomRequestId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TailorId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TailorUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BusinessName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CoverPhotoUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    AverageRating = table.Column<double>(type: "double precision", nullable: true),
                    RatingCount = table.Column<int>(type: "integer", nullable: false),
                    CompletedOrders = table.Column<int>(type: "integer", nullable: false),
                    DistanceKm = table.Column<double>(type: "double precision", nullable: false),
                    Score = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomRequestMatches", x => new { x.CustomRequestId, x.TailorId });
                    table.ForeignKey(
                        name: "FK_CustomRequestMatches_CustomRequests_CustomRequestId",
                        column: x => x.CustomRequestId,
                        principalTable: "CustomRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomRequestPhotos",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomRequestId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomRequestPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomRequestPhotos_CustomRequests_CustomRequestId",
                        column: x => x.CustomRequestId,
                        principalTable: "CustomRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomRequestQuotes",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomRequestId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TailorId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TailorUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    TurnaroundDays = table.Column<int>(type: "integer", nullable: false),
                    PriceMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomRequestQuotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomRequestQuotes_CustomRequests_CustomRequestId",
                        column: x => x.CustomRequestId,
                        principalTable: "CustomRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CustomQuoteId",
                table: "Orders",
                column: "CustomQuoteId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CustomRequestId",
                table: "Orders",
                column: "CustomRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequestMatches_TailorId",
                table: "CustomRequestMatches",
                column: "TailorId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequestPhotos_CustomRequestId",
                table: "CustomRequestPhotos",
                column: "CustomRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequestQuotes_CustomRequestId_TailorId",
                table: "CustomRequestQuotes",
                columns: new[] { "CustomRequestId", "TailorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequestQuotes_TailorId",
                table: "CustomRequestQuotes",
                column: "TailorId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequests_CustomerUserId_Status_CreatedAtUtc",
                table: "CustomRequests",
                columns: new[] { "CustomerUserId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequests_Status_ExpiresAtUtc",
                table: "CustomRequests",
                columns: new[] { "Status", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomRequestMatches");

            migrationBuilder.DropTable(
                name: "CustomRequestPhotos");

            migrationBuilder.DropTable(
                name: "CustomRequestQuotes");

            migrationBuilder.DropTable(
                name: "CustomRequests");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CustomQuoteId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CustomRequestId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CustomQuoteId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CustomRequestId",
                table: "Orders");
        }
    }
}
