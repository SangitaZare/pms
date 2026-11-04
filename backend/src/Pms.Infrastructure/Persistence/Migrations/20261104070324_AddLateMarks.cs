using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLateMarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsLate",
                table: "AttendanceRecords",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Days already recorded: mark the ones that started after the default cut-off of 9:45 AM IST (585 minutes after midnight;
            // IST is UTC+5:30). Weekend and holiday work (Extra Day) is never late. From now on the flag is set at check-in.
            migrationBuilder.Sql(@"
                UPDATE AttendanceRecords SET IsLate = 1
                WHERE [Status] <> 'ExtraDay'
                  AND DATEPART(HOUR, DATEADD(MINUTE, 330, CheckInUtc)) * 60 + DATEPART(MINUTE, DATEADD(MINUTE, 330, CheckInUtc)) > 585");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsLate",
                table: "AttendanceRecords");
        }
    }
}
