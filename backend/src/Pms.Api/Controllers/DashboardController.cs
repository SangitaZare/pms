using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Dashboard;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
public class DashboardController(IDashboardService dashboard) : ControllerBase
{
    /// <summary>The employee's day at a glance. HR use it for their own attendance too.</summary>
    [HttpGet("employee")]
    [Authorize(Roles = $"{Roles.Employee},{Roles.HR}")]
    public async Task<ActionResult<EmployeeDashboardDto>> Employee(CancellationToken ct) =>
        await dashboard.GetEmployeeAsync(ct);

    /// <summary>The whole company today. Search and departmentId narrow the live table only.</summary>
    [HttpGet("hr")]
    [Authorize(Roles = $"{Roles.HR},{Roles.Admin}")]
    public async Task<ActionResult<HrDashboardDto>> Hr([FromQuery] HrDashboardQuery query, CancellationToken ct) =>
        await dashboard.GetHrAsync(query, ct);
}
