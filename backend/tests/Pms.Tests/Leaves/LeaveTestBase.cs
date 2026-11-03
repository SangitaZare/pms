using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Leaves;
using Pms.Domain.Enums;
using Pms.Infrastructure.Leaves;
using Pms.Infrastructure.Persistence;
using Pms.Tests.Support;

namespace Pms.Tests.Leaves;

/// <summary>The shared test world plus a LeaveService wired to it. Today is Tuesday 3 Nov 2026.</summary>
public abstract class LeaveTestBase : TestWorld
{
    protected readonly LeaveService Service;

    protected LeaveTestBase() => Service = new LeaveService(Db, Caller, new NotificationPublisher(Db), Clock, NullLogger<LeaveService>.Instance);

    /// <summary>An application for the given days of November 2026 (Casual Leave unless told otherwise).</summary>
    protected ApplyLeaveRequest Req(int day, int? toDay = null, int? type = null, bool half = false, HalfDaySession? session = null,
        string reason = "Family function next week", int month = 11, int? toMonth = null) =>
        new(type ?? CasualId, D(day, month), D(toDay ?? day, toMonth ?? month), half, half ? session ?? HalfDaySession.FirstHalf : null, reason);

    protected async Task<LeaveRequestDto> ApplyAsRahulAsync(int day, int? toDay = null, int? type = null)
    {
        As(Rahul);
        return await Service.ApplyAsync(Req(day, toDay, type));
    }
}
