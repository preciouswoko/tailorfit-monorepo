using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddOnboardingAndPopups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OnboardingSlides",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ImageObjectKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Badge = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnboardingSlides", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PopupCampaigns",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ImageObjectKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    TargetAudience = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    TargetUserIdsCsv = table.Column<string>(type: "character varying(14000)", maxLength: 14000, nullable: true),
                    Title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Body = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    CtaLabel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CtaRoute = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StartsAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndsAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PopupCampaigns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PopupDismissals",
                columns: table => new
                {
                    PopupCampaignId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DismissedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PopupDismissals", x => new { x.PopupCampaignId, x.UserId });
                    table.ForeignKey(
                        name: "FK_PopupDismissals_PopupCampaigns_PopupCampaignId",
                        column: x => x.PopupCampaignId,
                        principalTable: "PopupCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OnboardingSlides_IsActive_SortOrder",
                table: "OnboardingSlides",
                columns: new[] { "IsActive", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_PopupCampaigns_IsActive_CreatedAtUtc",
                table: "PopupCampaigns",
                columns: new[] { "IsActive", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PopupDismissals_UserId",
                table: "PopupDismissals",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OnboardingSlides");

            migrationBuilder.DropTable(
                name: "PopupDismissals");

            migrationBuilder.DropTable(
                name: "PopupCampaigns");
        }
    }
}
