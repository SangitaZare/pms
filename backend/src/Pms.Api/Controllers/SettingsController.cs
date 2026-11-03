using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Settings;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

/// <summary>Work hours, day-status thresholds and break limits. Leave quotas are edited through /api/leave-types.</summary>
[ApiController]
[Route("api/settings")]
[Authorize(Roles = Roles.Admin)]
public class SettingsController(ISettingsService settings) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<WorkSettingsDto>> Get(CancellationToken ct) =>
        await settings.GetAsync(ct);

    /// <summary>Changes apply from the next check-out; days already closed keep their status.</summary>
    [HttpPut]
    public async Task<ActionResult<WorkSettingsDto>> Update(WorkSettingsDto request, CancellationToken ct) =>
        await settings.UpdateAsync(request, ct);
}
