using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TailorFit.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTailoringMeasurements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Values_AcrossBackCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_AcrossChestCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_AgbadaLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_AgbadaWidthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_ArmholeCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_BustSpanCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_CalfCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_CrotchDepthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_CrotchLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_ElbowCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_ElbowLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_ForearmCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_GownLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_HalfLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_HeadCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_HighHipCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_JacketLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_KneeLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_LowerWaistCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_ShoulderToBustCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_ShoulderToUnderbustCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_SkirtLengthCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_SleeveHemCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_StomachCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_TrouserBottomCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Values_UnderbustCm",
                table: "MeasurementVersions",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Values_AcrossBackCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_AcrossChestCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_AgbadaLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_AgbadaWidthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_ArmholeCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_BustSpanCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_CalfCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_CrotchDepthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_CrotchLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_ElbowCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_ElbowLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_ForearmCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_GownLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_HalfLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_HeadCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_HighHipCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_JacketLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_KneeLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_LowerWaistCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_ShoulderToBustCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_ShoulderToUnderbustCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_SkirtLengthCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_SleeveHemCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_StomachCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_TrouserBottomCm",
                table: "MeasurementVersions");

            migrationBuilder.DropColumn(
                name: "Values_UnderbustCm",
                table: "MeasurementVersions");
        }
    }
}
