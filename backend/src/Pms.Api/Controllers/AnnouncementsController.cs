using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Announcements;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/announcements")]
public class AnnouncementsController(IAnnouncementService announcements) : ControllerBase
{
    private const string Managers = $"{Roles.HR},{Roles.Admin}";

    /// <summary>
    /// Current announcements, pinned first and then newest first (take 1 to 100, default 50).
    /// HR and Admin can add includeExpired=true to see old ones too; for an Employee it is ignored.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AnnouncementDto>>> Get([FromQuery] AnnouncementQuery query, CancellationToken ct) =>
        Ok(await announcements.GetAsync(query, ct));

    /// <summary>Post an announcement. Everyone else is notified.</summary>
    [HttpPost]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<AnnouncementDto>> Create(SaveAnnouncementRequest request, CancellationToken ct)
    {
        var created = await announcements.CreateAsync(request, ct);
        return Created($"api/announcements/{created.Id}", created);
    }

    /// <summary>Change an announcement. People are not notified again.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<AnnouncementDto>> Update(int id, SaveAnnouncementRequest request, CancellationToken ct) =>
        await announcements.UpdateAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await announcements.DeleteAsync(id, ct);
        return NoContent();
    }
}
