using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDesignVideo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VideoContentType",
                table: "Designs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VideoObjectKey",
                table: "Designs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VideoContentType",
                table: "Designs");

            migrationBuilder.DropColumn(
                name: "VideoObjectKey",
                table: "Designs");
        }
    }
}
