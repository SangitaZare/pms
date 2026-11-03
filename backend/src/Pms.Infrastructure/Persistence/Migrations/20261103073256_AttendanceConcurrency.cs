using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttendanceConcurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AttendanceBreaks_AttendanceRecordId",
                table: "AttendanceBreaks");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "AttendanceRecords",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceBreaks_AttendanceRecordId",
                table: "AttendanceBreaks",
                column: "AttendanceRecordId",
                unique: true,
                filter: "[EndUtc] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AttendanceBreaks_AttendanceRecordId",
                table: "AttendanceBreaks");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "AttendanceRecords");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceBreaks_AttendanceRecordId",
                table: "AttendanceBreaks",
                column: "AttendanceRecordId");
        }
    }
}
