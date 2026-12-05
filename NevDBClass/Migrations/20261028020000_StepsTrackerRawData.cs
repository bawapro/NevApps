using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NevDBClass.Migrations
{
    /// <inheritdoc />
    public partial class StepsTrackerRawData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RawData",
                table: "StepsTrackers",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RawData",
                table: "StepsTrackers");
        }
    }
}
