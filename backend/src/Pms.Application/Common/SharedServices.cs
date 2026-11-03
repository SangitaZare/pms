using Pms.Domain.Enums;
using Pms.Domain.Rules;

namespace Pms.Application.Common;

/// <summary>The Admin-editable thresholds from SystemSettings, falling back to the spec defaults.</summary>
public interface IWorkSettingsProvider
{
    Task<WorkSettings> GetAsync(CancellationToken ct = default);
}

/// <summary>
/// Queues bell notifications on the current unit of work. Nothing is saved here: the caller's own save commits
/// the notification together with the change that caused it, so one can never exist without the other.
/// </summary>
public interface INotificationPublisher
{
    void Add(int recipientEmployeeId, NotificationType type, string title, string message, string? link = null);

    /// <summary>Queues the same notification for every active HR employee, optionally skipping one.</summary>
    Task AddForHrAsync(NotificationType type, string title, string message, string? link = null, int? exceptEmployeeId = null, CancellationToken ct = default);

    /// <summary>Queues the same notification for every active employee (HR and Admin included), optionally skipping the person who caused it.</summary>
    Task AddForEveryoneAsync(NotificationType type, string title, string message, string? link = null, int? exceptEmployeeId = null, CancellationToken ct = default);

    /// <summary>Queues the same notification for every active Admin. Used when HR's own leave needs an approver.</summary>
    Task AddForAdminsAsync(NotificationType type, string title, string message, string? link = null, CancellationToken ct = default);
}

/// <summary>How dates, times and durations read in messages: IST, 03 Nov style, 6:30 PM.</summary>
public static class DisplayText
{
    public static string Date(DateOnly date) => date.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture);

    public static string TimeIst(DateTime utc) =>
        IstTime.ToIst(utc).ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"10 Nov", "10–11 Nov" or "30 Nov – 2 Dec".</summary>
    public static string DateRange(DateOnly from, DateOnly to)
    {
        if (from == to) return Date(from);
        if (from.Year == to.Year && from.Month == to.Month)
            return $"{from.Day}–{Date(to)}";
        return $"{Date(from)} – {Date(to)}";
    }

    /// <summary>"half day", "1 day", "2 days", "2.5 days".</summary>
    public static string Days(decimal days) => days switch
    {
        0.5m => "half day",
        1m => "1 day",
        _ => $"{days.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} days"
    };

    /// <summary>Minutes as "6h 40m", "45m" or "8h 00m".</summary>
    public static string Duration(int minutes) =>
        minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";

    public static string StatusLabel(AttendanceStatus status) => status switch
    {
        AttendanceStatus.InProgress => "In progress",
        AttendanceStatus.FullDay => "Full Day",
        AttendanceStatus.ShortDay => "Short Day",
        AttendanceStatus.HalfDay => "Half Day",
        AttendanceStatus.Absent => "Absent",
        AttendanceStatus.OnLeave => "On Leave",
        AttendanceStatus.HolidayWeekend => "Holiday / Weekend",
        AttendanceStatus.ExtraDay => "Extra Day",
        AttendanceStatus.MissedCheckout => "Missed Checkout",
        _ => status.ToString()
    };
}
