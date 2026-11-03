using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CalendarUniqueItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvents_EventType_StartDate_EndDate_Title",
                table: "CalendarEvents",
                columns: new[] { "EventType", "StartDate", "EndDate", "Title" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CalendarEvents_EventType_StartDate_EndDate_Title",
                table: "CalendarEvents");
        }
    }
}
