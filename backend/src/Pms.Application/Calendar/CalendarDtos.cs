using Pms.Domain.Enums;

namespace Pms.Application.Calendar;

public enum CalendarItemKind
{
    Holiday,
    Event,
    Leave,
    Birthday,
    Anniversary
}

/// <summary>The month view asks for the visible weeks, so the range is a few weeks, never a whole year.</summary>
public record CalendarQuery(DateOnly From, DateOnly To);

/// <summary>
/// One thing to draw on a day. Birthdays carry the day and month only (the date is in the year asked for),
/// so nobody's birth year can be worked out from the calendar.
/// </summary>
public record CalendarItemDto(
    CalendarItemKind Kind,
    int? Id,
    string Title,
    DateOnly Start,
    DateOnly End,
    string? Subtitle,
    string? Description,
    int? EmployeeId,
    bool IsMine);

public record SaveCalendarEventRequest(
    string Title,
    CalendarEventType Type,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Description);

/// <summary>DatesLocked is true for a holiday that has already started: only its title and description can change.</summary>
public record CalendarEventDto(
    int Id,
    string Title,
    CalendarEventType Type,
    DateOnly StartDate,
    DateOnly EndDate,
    string? Description,
    string CreatedBy,
    DateTime CreatedAtUtc,
    bool DatesLocked);
