using System.Globalization;
using System.Text;
using Pms.Domain.Rules;

namespace Pms.Application.Attendance;

/// <summary>Writes report rows as CSV for Excel: UTF-8 with a byte-order mark, times in IST, one row per employee per day.</summary>
public static class AttendanceCsv
{
    private static readonly string[] Header =
        ["Employee code", "Employee", "Date", "Check in (IST)", "Check out (IST)", "Break (h:mm)", "Worked (h:mm)", "Worked (hours)", "Status", "Late", "Corrected by HR", "Break limit exceeded"];

    public static byte[] Build(IEnumerable<AttendanceReportRowDto> rows)
    {
        var text = new StringBuilder();
        text.Append(string.Join(',', Header)).Append("\r\n");
        foreach (var r in rows)
        {
            string[] cells =
            [
                r.EmployeeCode, r.EmployeeName, r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Time(r.CheckInUtc), Time(r.CheckOutUtc), Duration(r.BreakMinutes), Duration(r.WorkedMinutes), Hours(r.WorkedMinutes),
                StatusText(r.Status), r.IsLate ? "Yes" : "No", r.IsCorrected ? "Yes" : "No", r.BreakLimitExceeded ? "Yes" : "No"
            ];
            text.Append(string.Join(',', cells.Select(Escape))).Append("\r\n");
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Time(DateTime? utc) => utc is null ? "" : IstTime.ToIst(utc.Value).ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Duration(int? minutes) => minutes is null ? "" : $"{minutes / 60}:{minutes % 60:00}";

    /// <summary>Worked time as decimal hours (8h 40m is 8.67) so Excel can sum a month without a custom [h]:mm format.</summary>
    private static string Hours(int? minutes) => minutes is null ? "" : (minutes.Value / 60.0).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>"FullDay" becomes "Full Day".</summary>
    private static string StatusText(Enum status)
    {
        var name = status.ToString();
        var text = new StringBuilder(name.Length + 2);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) text.Append(' ');
            text.Append(name[i]);
        }
        return text.ToString();
    }

    /// <summary>Quotes cells that need it, and defuses text Excel would run as a formula (=, +, -, @ at the start).</summary>
    public static string Escape(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
