namespace Pms.Domain.Rules;

/// <summary>Keys of the SystemSettings table. Values are stored as strings.</summary>
public static class SettingKeys
{
    public const string RequiredWorkMinutes = nameof(RequiredWorkMinutes);
    public const string ShortDayMinutes = nameof(ShortDayMinutes);
    public const string HalfDayMinutes = nameof(HalfDayMinutes);
    public const string LunchLimitMinutes = nameof(LunchLimitMinutes);
    public const string TeaLimitMinutes = nameof(TeaLimitMinutes);
    public const string LateAfterMinutes = nameof(LateAfterMinutes);

    public static IReadOnlyDictionary<string, string> Defaults { get; } = new Dictionary<string, string>
    {
        [RequiredWorkMinutes] = "480",
        [ShortDayMinutes] = "360",
        [HalfDayMinutes] = "240",
        [LunchLimitMinutes] = "45",
        [TeaLimitMinutes] = "15",
        [LateAfterMinutes] = "585"
    };
}
