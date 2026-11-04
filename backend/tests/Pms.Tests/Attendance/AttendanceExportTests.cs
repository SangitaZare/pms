using System.Text;
using Pms.Application.Attendance;
using Pms.Domain.Enums;

namespace Pms.Tests.Attendance;

public class AttendanceExportTests : AttendanceTestBase
{
    private static string Text(byte[] csv) => Encoding.UTF8.GetString(csv, 3, csv.Length - 3);   // skip the byte-order mark
    private static string[] Lines(byte[] csv) => Text(csv).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task Export_starts_with_a_byte_order_mark_so_Excel_reads_UTF8()
    {
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var csv = await Service.ExportReportCsvAsync(new AttendanceReportQuery(D(3), D(3)));

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csv[..3]);
        Assert.StartsWith("Employee code,Employee,Date,Check in (IST),Check out (IST),Break (h:mm),Worked (h:mm),Worked (hours),Status,Late,Corrected by HR,Break limit exceeded", Text(csv));
    }

    [Fact]
    public async Task Export_writes_times_in_IST_and_durations_as_hours_and_minutes()
    {
        await WorkAFullDayAsync();
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var lines = Lines(await Service.ExportReportCsvAsync(new AttendanceReportQuery(D(3), D(3), Status: AttendanceStatus.FullDay)));

        Assert.Equal(2, lines.Length);   // header + Rahul
        Assert.EndsWith(",Rahul Patil,2026-11-03,09:30,18:30,1:00,8:00,8.00,Full Day,No,No,No", lines[1].Substring(lines[1].IndexOf(',') + 0));
    }

    [Theory]
    [InlineData(520, "8:40", "8.67")]
    [InlineData(483, "8:03", "8.05")]
    [InlineData(0, "0:00", "0.00")]
    [InlineData(2910, "48:30", "48.50")]
    public void Worked_time_is_given_as_h_mm_and_as_decimal_hours_for_summing(int minutes, string hm, string decimalHours)
    {
        var row = new AttendanceReportRowDto(1, 1, "EMP0001", "A B", D(3), null, null, 0, minutes, AttendanceStatus.FullDay, false, false);

        var cells = Lines(AttendanceCsv.Build([row]))[1].Split(',');

        Assert.Equal(hm, cells[6]);
        Assert.Equal(decimalHours, cells[7]);
    }

    [Fact]
    public async Task Export_has_exactly_the_rows_of_the_report_not_just_one_page()
    {
        Clock.SetIst(2026, 11, 5, 9, 0);
        As(Priya);
        var query = new AttendanceReportQuery(D(2), D(4), PageSize: 1);

        var report = await Service.GetReportAsync(query);
        var csv = Lines(await Service.ExportReportCsvAsync(query));

        Assert.Single(report.Items);
        Assert.True(report.Total > 1);
        Assert.Equal(report.Total, csv.Length - 1);
    }

    [Fact]
    public async Task Export_lists_derived_absent_days_with_empty_time_cells()
    {
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var lines = Lines(await Service.ExportReportCsvAsync(new AttendanceReportQuery(D(3), D(3), EmployeeId: Sneha.Id)));

        Assert.Single(lines.Skip(1));
        Assert.EndsWith(",Sneha Kulkarni,2026-11-03,,,,,,Absent,No,No,No", lines[1].Substring(lines[1].IndexOf(',')));
    }

    [Fact]
    public async Task Export_of_a_range_with_nothing_in_it_is_just_the_header()
    {
        Clock.SetIst(2026, 11, 4, 9, 0);
        As(Priya);

        var lines = Lines(await Service.ExportReportCsvAsync(new AttendanceReportQuery(D(10), D(12))));   // all in the future

        Assert.Single(lines);
    }

    [Theory]
    [InlineData("Patil, Rahul", "\"Patil, Rahul\"")]
    [InlineData("Rahul \"RP\" Patil", "\"Rahul \"\"RP\"\" Patil\"")]
    [InlineData("Line1\nLine2", "\"Line1\nLine2\"")]
    [InlineData("Plain Name", "Plain Name")]
    [InlineData("", "")]
    public void Cells_with_commas_quotes_or_line_breaks_are_quoted(string input, string expected) =>
        Assert.Equal(expected, AttendanceCsv.Escape(input));

    [Theory]
    [InlineData("=SUM(A1:A9)", "'=SUM(A1:A9)")]
    [InlineData("+1+1", "'+1+1")]
    [InlineData("-2", "'-2")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("=HYPERLINK(\"http://x\",\"y\")", "\"'=HYPERLINK(\"\"http://x\"\",\"\"y\"\")\"")]
    public void Text_that_Excel_would_run_as_a_formula_is_defused(string input, string expected) =>
        Assert.Equal(expected, AttendanceCsv.Escape(input));
}
