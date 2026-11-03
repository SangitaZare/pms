using Microsoft.AspNetCore.Mvc;
using Pms.Application.Employees;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/departments")]
public class DepartmentsController(IDepartmentService departments) : ControllerBase
{
    /// <summary>Active departments, for dropdowns. Any signed-in user.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> List(CancellationToken ct) =>
        Ok(await departments.ListAsync(ct));
}
