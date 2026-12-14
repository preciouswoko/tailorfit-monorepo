using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPopupQuestionnaires : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ImageObjectKey",
                table: "PopupCampaigns",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "PopupCampaigns",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Graphic");

            migrationBuilder.AddColumn<string>(
                name: "QuestionsJson",
                table: "PopupCampaigns",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PopupResponses",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PopupCampaignId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserRole = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AnswersJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PopupResponses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PopupResponses_PopupCampaigns_PopupCampaignId",
                        column: x => x.PopupCampaignId,
                        principalTable: "PopupCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PopupResponses_PopupCampaignId_SubmittedAtUtc",
                table: "PopupResponses",
                columns: new[] { "PopupCampaignId", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PopupResponses_PopupCampaignId_UserId",
                table: "PopupResponses",
                columns: new[] { "PopupCampaignId", "UserId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PopupResponses");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "PopupCampaigns");

            migrationBuilder.DropColumn(
                name: "QuestionsJson",
                table: "PopupCampaigns");

            migrationBuilder.AlterColumn<string>(
                name: "ImageObjectKey",
                table: "PopupCampaigns",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256,
                oldNullable: true);
        }
    }
}
