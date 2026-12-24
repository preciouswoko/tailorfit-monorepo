using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCollectionCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CollectionCode",
                table: "Orders",
                type: "character(4)",
                fixedLength: true,
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CollectionCodeFailures",
                table: "Orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CollectionLockedUntilUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            // Orders already waiting to be collected in person need a code too. gen_random_uuid() is a secure source.
            migrationBuilder.Sql("""
                UPDATE "Orders"
                SET "CollectionCode" = lpad((('x' || substr(md5(gen_random_uuid()::text), 1, 8))::bit(32)::bigint % 10000)::text, 4, '0')
                WHERE "Status" = 'ReadyForPickup' AND "DlvMethod" = 'SelfPickup';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CollectionCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CollectionCodeFailures",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CollectionLockedUntilUtc",
                table: "Orders");
        }
    }
}
