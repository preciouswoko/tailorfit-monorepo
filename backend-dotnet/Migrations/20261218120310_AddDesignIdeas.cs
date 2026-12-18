using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDesignIdeas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DesignSpec",
                table: "Orders",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DesignSpec",
                table: "CustomRequests",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DesignIdeas",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CustomerUserId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FabricObjectKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FabricContentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    JobStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConceptsRequested = table.Column<int>(type: "integer", nullable: false),
                    JobStartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    JobFinishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    JobError = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ConceptModel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FabricColours = table.Column<string>(type: "jsonb", nullable: false),
                    FabricPattern = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Answers = table.Column<string>(type: "jsonb", nullable: false),
                    ChosenOptionId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ChosenAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignIdeas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DesignIdeaOptions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DesignIdeaId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ImageObjectKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DesignId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    TailorId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    TailorBusinessName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    PriceMinor = table.Column<long>(type: "bigint", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    TurnaroundDays = table.Column<int>(type: "integer", nullable: true),
                    Prompt = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesignIdeaOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DesignIdeaOptions_DesignIdeas_DesignIdeaId",
                        column: x => x.DesignIdeaId,
                        principalTable: "DesignIdeas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DesignIdeaOptions_DesignIdeaId_Kind_Position",
                table: "DesignIdeaOptions",
                columns: new[] { "DesignIdeaId", "Kind", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DesignIdeas_CustomerUserId_CreatedAtUtc",
                table: "DesignIdeas",
                columns: new[] { "CustomerUserId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DesignIdeaOptions");

            migrationBuilder.DropTable(
                name: "DesignIdeas");

            migrationBuilder.DropColumn(
                name: "DesignSpec",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DesignSpec",
                table: "CustomRequests");
        }
    }
}
