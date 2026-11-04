using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Settings;

namespace Pms.Api.Controllers;

/// <summary>The company's work hours and break limits, read-only, so the Help page can quote the real numbers. Changing them is Admin-only, under /api/settings.</summary>
[ApiController]
[Route("api/work-rules")]
[Authorize]
public class WorkRulesController(ISettingsService settings) : ControllerBase
{
    /// <summary>Required hours, the Short Day and Half Day thresholds, and the Lunch and Tea break limits. Any signed-in user.</summary>
    [HttpGet]
    public async Task<ActionResult<WorkSettingsDto>> Get(CancellationToken ct) =>
        await settings.GetAsync(ct);
}
