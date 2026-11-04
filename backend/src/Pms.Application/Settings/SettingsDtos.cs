using FluentValidation;

namespace Pms.Application.Settings;

/// <summary>
/// The Admin-editable work rules, all in minutes. Changes apply to days checked out from now on;
/// days already closed keep the status they were given. LateAfterMinutes is the time of day (IST, minutes after midnight, default
/// 585 = 9:45 AM) after which a check-in is a late mark; 1440 (midnight) turns late marks off. It applies to check-ins from now on.
/// </summary>
public record WorkSettingsDto(
    int RequiredWorkMinutes,
    int ShortDayMinutes,
    int HalfDayMinutes,
    int LunchLimitMinutes,
    int TeaLimitMinutes,
    int LateAfterMinutes = 585);

public interface ISettingsService
{
    Task<WorkSettingsDto> GetAsync(CancellationToken ct = default);
    Task<WorkSettingsDto> UpdateAsync(WorkSettingsDto settings, CancellationToken ct = default);
}

public class WorkSettingsDtoValidator : AbstractValidator<WorkSettingsDto>
{
    public WorkSettingsDtoValidator()
    {
        RuleFor(x => x.RequiredWorkMinutes).InclusiveBetween(60, 960)
            .WithMessage("Required work time must be between 1 and 16 hours.");

        // Full Day > Short Day > Half Day, otherwise a day could never be marked Short or Half.
        RuleFor(x => x.ShortDayMinutes).Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage("Short Day threshold must be more than zero.")
            .Must((s, short_) => short_ < s.RequiredWorkMinutes).WithMessage("Short Day threshold must be less than the required work time.");

        RuleFor(x => x.HalfDayMinutes).Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage("Half Day threshold must be more than zero.")
            .Must((s, half) => half < s.ShortDayMinutes).WithMessage("Half Day threshold must be less than the Short Day threshold.");

        RuleFor(x => x.LunchLimitMinutes).InclusiveBetween(5, 240).WithMessage("Lunch limit must be between 5 and 240 minutes.");
        RuleFor(x => x.TeaLimitMinutes).InclusiveBetween(5, 120).WithMessage("Tea limit must be between 5 and 120 minutes.");

        RuleFor(x => x.LateAfterMinutes).InclusiveBetween(360, 1440)
            .WithMessage("The late-arrival time must be between 6:00 AM and midnight (midnight turns late marks off).");
    }
}
