using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Employees;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/employees")]
[Authorize(Roles = $"{Roles.HR},{Roles.Admin}")]
public class EmployeesController(IEmployeeService employees) : ControllerBase
{
    /// <summary>List with search, department, status and paging.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<EmployeeDto>>> List([FromQuery] EmployeeListQuery query, CancellationToken ct) =>
        await employees.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<EmployeeDto>> Get(int id, CancellationToken ct) =>
        await employees.GetAsync(id, ct);

    /// <summary>Creates the employee and their login; returns the temporary password once.</summary>
    [HttpPost]
    public async Task<ActionResult<CreateEmployeeResponse>> Create(SaveEmployeeRequest request, CancellationToken ct)
    {
        var created = await employees.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Employee.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<EmployeeDto>> Update(int id, SaveEmployeeRequest request, CancellationToken ct) =>
        await employees.UpdateAsync(id, request, ct);

    /// <summary>Activate or deactivate.</summary>
    [HttpPatch("{id:int}/status")]
    public async Task<ActionResult<EmployeeDto>> SetStatus(int id, SetEmployeeStatusRequest request, CancellationToken ct) =>
        await employees.SetStatusAsync(id, request.IsActive, ct);

    /// <summary>New temporary password; the employee must change it at next login.</summary>
    [HttpPost("{id:int}/reset-password")]
    public async Task<ActionResult<ResetPasswordResponse>> ResetPassword(int id, CancellationToken ct) =>
        await employees.ResetPasswordAsync(id, ct);

    /// <summary>Remove a lockout before the 15 minutes are up.</summary>
    [HttpPost("{id:int}/unlock")]
    public async Task<ActionResult<EmployeeDto>> Unlock(int id, CancellationToken ct) =>
        await employees.UnlockAsync(id, ct);
}
