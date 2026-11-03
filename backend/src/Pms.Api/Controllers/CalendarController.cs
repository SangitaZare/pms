using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Calendar;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/calendar")]
public class CalendarController(ICalendarService calendar) : ControllerBase
{
    private const string Managers = $"{Roles.HR},{Roles.Admin}";

    /// <summary>
    /// Holidays, events, approved leave, birthdays and work anniversaries for a date range (at most 93 days).
    /// An Employee sees only their own leave; HR and Admin see everyone's.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CalendarItemDto>>> Get([FromQuery] CalendarQuery query, CancellationToken ct) =>
        Ok(await calendar.GetAsync(query, ct));

    /// <summary>The next holidays and events, for the Upcoming list. Add kind=Holiday for holidays only.</summary>
    [HttpGet("upcoming")]
    public async Task<ActionResult<IReadOnlyList<CalendarItemDto>>> Upcoming(
        [FromQuery] int take = 5, [FromQuery] CalendarItemKind? kind = null, CancellationToken ct = default) =>
        Ok(await calendar.GetUpcomingAsync(take, kind, ct));

    /// <summary>Add a holiday or event. Everyone else is notified.</summary>
    [HttpPost("events")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<CalendarEventDto>> Create(SaveCalendarEventRequest request, CancellationToken ct)
    {
        var created = await calendar.CreateEventAsync(request, ct);
        return Created($"api/calendar/events/{created.Id}", created);
    }

    [HttpPut("events/{id:int}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<CalendarEventDto>> Update(int id, SaveCalendarEventRequest request, CancellationToken ct) =>
        await calendar.UpdateEventAsync(id, request, ct);

    [HttpDelete("events/{id:int}")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await calendar.DeleteEventAsync(id, ct);
        return NoContent();
    }
}
