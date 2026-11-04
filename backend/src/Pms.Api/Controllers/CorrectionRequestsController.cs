using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Pms.Application.Attendance;
using Pms.Application.Employees;
using Pms.Domain.Common;

namespace Pms.Api.Controllers;

/// <summary>Employees (and HR, for their own days) asking for attendance corrections, and HR or Admin deciding them.</summary>
[ApiController]
[Route("api/correction-requests")]
public class CorrectionRequestsController(ICorrectionRequestService requests) : ControllerBase
{
    private const string Staff = $"{Roles.Employee},{Roles.HR}";
    private const string Managers = $"{Roles.HR},{Roles.Admin}";

    /// <summary>
    /// Ask for one of your own days to be corrected (the last 30 days, not today's open day). Give the right check-in and
    /// check-out and a reason; breaks stay as recorded. HR is notified.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<CorrectionRequestDto>> Create(CreateCorrectionRequest request, CancellationToken ct)
    {
        var created = await requests.CreateAsync(request, ct);
        return Created($"api/correction-requests/{created.Id}", created);
    }

    /// <summary>Your own requests, newest first (the latest 50).</summary>
    [HttpGet("my")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<IReadOnlyList<CorrectionRequestDto>>> My(CancellationToken ct) =>
        Ok(await requests.GetMineAsync(ct));

    /// <summary>Withdraw your own request while it is still pending.</summary>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = Staff)]
    public async Task<ActionResult<CorrectionRequestDto>> Cancel(int id, CancellationToken ct) =>
        await requests.CancelAsync(id, ct);

    // ---- HR and Admin ----

    /// <summary>All requests, filterable, e.g. ?status=Pending. Pending lists oldest first.</summary>
    [HttpGet]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<PagedResult<CorrectionRequestDto>>> List([FromQuery] CorrectionRequestListQuery query, CancellationToken ct) =>
        await requests.ListAsync(query, ct);

    /// <summary>Approve: the day is corrected to the requested times and the employee is told. Optional comment. Never your own.</summary>
    [HttpPost("{id:int}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<CorrectionRequestDto>> Approve(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewCorrectionRequest? request, CancellationToken ct) =>
        await requests.ApproveAsync(id, request?.Comment, ct);

    /// <summary>Reject, with a required comment. Never your own.</summary>
    [HttpPost("{id:int}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult<CorrectionRequestDto>> Reject(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewCorrectionRequest? request, CancellationToken ct) =>
        await requests.RejectAsync(id, request?.Comment ?? string.Empty, ct);
}
