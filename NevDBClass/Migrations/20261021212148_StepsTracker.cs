using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NevDBClass.Migrations
{
    /// <inheritdoc />
    public partial class StepsTracker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StepsTrackers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    StartDateTime = table.Column<string>(type: "TEXT", nullable: false),
                    EndDateTime = table.Column<string>(type: "TEXT", nullable: false),
                    Start = table.Column<string>(type: "TEXT COLLATE NOCASE", nullable: false),
                    End = table.Column<string>(type: "TEXT COLLATE NOCASE", nullable: false),
                    Steps = table.Column<int>(type: "INTEGER", nullable: false),
                    Distance = table.Column<decimal>(type: "TEXT", nullable: false),
                    Mode = table.Column<string>(type: "TEXT COLLATE NOCASE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StepsTrackers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StepsTrackers_StartDateTime_EndDateTime_Start_End_Steps_Distance_Mode",
                table: "StepsTrackers",
                columns: new[] { "StartDateTime", "EndDateTime", "Start", "End", "Steps", "Distance", "Mode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StepsTrackers");
        }
    }
}
