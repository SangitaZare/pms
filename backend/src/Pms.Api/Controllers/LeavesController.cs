using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Pms.Application.Employees;
using Pms.Application.Leaves;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

[ApiController]
public class LeavesController(ILeaveService leaves) : ControllerBase
{
    private const string Staff = $"{Roles.Employee},{Roles.HR}";
    private const string Managers = $"{Roles.HR},{Roles.Admin}";

    // ---- leave types ----

    /// <summary>Leave types for the apply form. Admin also sees inactive ones, to edit them.</summary>
    [HttpGet("api/leave-types")]
    public async Task<ActionResult<IReadOnlyList<LeaveTypeDto>>> Types(CancellationToken ct) =>
        Ok(await leaves.GetTypesAsync(includeInactive: User.IsInRole(Roles.Admin), ct));

    /// <summary>Change quota and rules.</summary>
    [HttpPut("api/leave-types/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<LeaveTypeDto>> UpdateType(int id, UpdateLeaveTypeRequest request, CancellationToken ct) =>
        await leaves.UpdateTypeAsync(id, request, ct);

    // ---- own leave ----

    /// <summary>Own balance per type for a calendar year (the current one when omitted).</summary>
    [HttpGet("api/leaves/balance")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<LeaveBalancesDto>> Balance([FromQuery] int? year, CancellationToken ct) =>
        await leaves.GetBalanceAsync(year, ct);

    /// <summary>Working days in a range, skipping weekends and holidays, before applying.</summary>
    [HttpGet("api/leaves/calculate")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<LeaveCalculationDto>> Calculate([FromQuery] CalculateLeaveRequest request, CancellationToken ct) =>
        await leaves.CalculateAsync(request, ct);

    /// <summary>Own requests, newest first.</summary>
    [HttpGet("api/leaves/my")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<IReadOnlyList<LeaveRequestDto>>> My([FromQuery] int? year, CancellationToken ct) =>
        Ok(await leaves.GetMyAsync(year, ct));

    [HttpPost("api/leaves")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<LeaveRequestDto>> Apply(ApplyLeaveRequest request, CancellationToken ct)
    {
        var created = await leaves.ApplyAsync(request, ct);
        return Created($"api/leaves/{created.Id}", created);
    }

    /// <summary>Cancel own request while it is still pending.</summary>
    [HttpPost("api/leaves/{id:int}/cancel")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<LeaveRequestDto>> Cancel(int id, CancellationToken ct) =>
        await leaves.CancelAsync(id, ct);

    // ---- HR and Admin ----

    /// <summary>All requests, filterable, e.g. ?status=Pending. Pending lists oldest first.</summary>
    [HttpGet("api/leaves")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<PagedResult<LeaveRequestDto>>> List([FromQuery] LeaveListQuery query, CancellationToken ct) =>
        await leaves.ListAsync(query, ct);

    /// <summary>Approve, with an optional comment. Never your own.</summary>
    [HttpPost("api/leaves/{id:int}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<LeaveRequestDto>> Approve(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewLeaveRequest? request, CancellationToken ct) =>
        await leaves.ApproveAsync(id, request?.Comment, ct);

    /// <summary>Reject, with a required comment. Never your own.</summary>
    [HttpPost("api/leaves/{id:int}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<LeaveRequestDto>> Reject(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewLeaveRequest? request, CancellationToken ct) =>
        await leaves.RejectAsync(id, request?.Comment ?? string.Empty, ct);

    /// <summary>Cancel approved leave that has not started yet. The days return to the balance.</summary>
    [HttpPost("api/leaves/{id:int}/revoke")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<LeaveRequestDto>> Revoke(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewLeaveRequest? request, CancellationToken ct) =>
        await leaves.RevokeAsync(id, request?.Comment, ct);
}
