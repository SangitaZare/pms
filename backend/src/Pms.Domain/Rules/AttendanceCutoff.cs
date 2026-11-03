namespace Pms.Domain.Rules;

/// <summary>A day still open at 11:59 PM IST is closed as Missed Checkout until HR corrects it.</summary>
public static class AttendanceCutoff
{
    public static readonly TimeOnly CloseTime = new(23, 59);

    /// <summary>The UTC instant the given IST work date closes.</summary>
    public static DateTime Utc(DateOnly workDate) => IstTime.ToUtc(workDate, CloseTime);
}
