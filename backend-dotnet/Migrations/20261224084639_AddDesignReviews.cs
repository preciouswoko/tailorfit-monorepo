using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDesignReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DesignReviews",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    OrderId = table.Column<string>(type: "text", nullable: false),
                    DesignId = table.Column<string>(type: "text", nullable: true),
                    TailorId = table.Column<string>(type: "text", nullable: false),
                    CustomerUserId = table.Column<string>(type: "text", nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    Condition = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Comment = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AdminModerationNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ModeratedByUserId = table.Column<string>(type: "text", nullable: true),
                    ModeratedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignReviews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DesignReviewPhotos",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    ReviewId = table.Column<string>(type: "text", nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignReviewPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DesignReviewPhotos_DesignReviews_ReviewId",
                        column: x => x.ReviewId,
                        principalTable: "DesignReviews",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DesignReviewPhotos_ReviewId",
                table: "DesignReviewPhotos",
                column: "ReviewId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignReviews_CustomerUserId",
                table: "DesignReviews",
                column: "CustomerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DesignReviews_DesignId_Status_CreatedAtUtc",
                table: "DesignReviews",
                columns: new[] { "DesignId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DesignReviews_OrderId",
                table: "DesignReviews",
                column: "OrderId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DesignReviewPhotos");

            migrationBuilder.DropTable(
                name: "DesignReviews");
        }
    }
}
