namespace Pms.Application.Calendar;

public interface ICalendarService
{
    /// <summary>
    /// Holidays, events, approved leave, birthdays and work anniversaries for a date range.
    /// An Employee sees only their own leave; HR and Admin see everyone's. Everyone sees birthdays and anniversaries.
    /// </summary>
    Task<IReadOnlyList<CalendarItemDto>> GetAsync(CalendarQuery query, CancellationToken ct = default);

    /// <summary>The next holidays and events from today, including one that is under way.</summary>
    Task<IReadOnlyList<CalendarItemDto>> GetUpcomingAsync(int take, CancellationToken ct = default);

    /// <summary>Adds a holiday or event and tells everyone else.</summary>
    Task<CalendarEventDto> CreateEventAsync(SaveCalendarEventRequest request, CancellationToken ct = default);

    Task<CalendarEventDto> UpdateEventAsync(int id, SaveCalendarEventRequest request, CancellationToken ct = default);
    Task DeleteEventAsync(int id, CancellationToken ct = default);
}
