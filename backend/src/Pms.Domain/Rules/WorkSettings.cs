namespace Pms.Domain.Rules;

/// <summary>Admin-editable thresholds (SystemSettings). Defaults match the Phase 1 spec.</summary>
public record WorkSettings(
    int RequiredWorkMinutes = 480,
    int ShortDayMinutes = 360,
    int HalfDayMinutes = 240,
    int LunchLimitMinutes = 45,
    int TeaLimitMinutes = 15,
    int LateAfterMinutes = LateMarkCalculator.DefaultLateAfterMinutes)
{
    public static WorkSettings Default { get; } = new();
}
