using FluentValidation;

namespace Pms.Application.Attendance;

public class StartBreakRequestValidator : AbstractValidator<StartBreakRequest>
{
    public StartBreakRequestValidator() =>
        RuleFor(x => x.Type).IsInEnum().WithMessage("Choose Lunch, Tea or Personal.");
}

public class AttendanceReportQueryValidator : AbstractValidator<AttendanceReportQuery>
{
    public const int MaxDays = 93;

    public AttendanceReportQueryValidator()
    {
        RuleFor(x => x.From).Must(d => d != default).WithMessage("Choose a start date.");
        RuleFor(x => x.To).Must(d => d != default).WithMessage("Choose an end date.");
        RuleFor(x => x.To).Cascade(CascadeMode.Stop)
            .Must((q, to) => to >= q.From).WithMessage("The end date must be on or after the start date.")
            .Must((q, to) => to.DayNumber - q.From.DayNumber < MaxDays).WithMessage($"Choose a range of at most {MaxDays} days.")
            .When(x => x.From != default && x.To != default);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Page starts at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200).WithMessage("Page size must be between 1 and 200.");
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status.HasValue).WithMessage("Unknown status.");
    }
}

public class LiveAttendanceQueryValidator : AbstractValidator<LiveAttendanceQuery>
{
    public LiveAttendanceQueryValidator() =>
        RuleFor(x => x.Search).MaximumLength(100).WithMessage("Search text is too long.");
}

public class CorrectAttendanceRequestValidator : AbstractValidator<CorrectAttendanceRequest>
{
    public const int MaxBreaks = 20;

    public CorrectAttendanceRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("A reason is required.")
            .Must(r => r.Trim().Length >= 10).WithMessage("Give a reason of at least 10 characters.")
            .Must(r => r.Trim().Length <= 500).WithMessage("The reason can be at most 500 characters.");

        RuleFor(x => x.CheckIn).Must(d => d != default).WithMessage("Check-in time is required.");
        RuleFor(x => x.CheckOut).Must(d => d != default).WithMessage("Check-out time is required.");

        RuleFor(x => x.CheckOut)
            .Must((x, checkOut) => checkOut > x.CheckIn).WithMessage("Check-out must be after check-in.")
            .Must((x, checkOut) => checkOut - x.CheckIn <= TimeSpan.FromHours(24)).WithMessage("A day cannot be longer than 24 hours.")
            .Must(checkOut => checkOut <= clock.GetUtcNow().AddMinutes(1)).WithMessage("Check-out cannot be in the future.")
            .When(x => x.CheckIn != default && x.CheckOut != default);

        RuleFor(x => x.Breaks).Must(b => b is null || b.Count <= MaxBreaks)
            .WithMessage($"At most {MaxBreaks} breaks can be recorded.");

        RuleForEach(x => x.Breaks).ChildRules(b =>
        {
            b.RuleFor(x => x.Type).IsInEnum().WithMessage("Choose Lunch, Tea or Personal.");
            b.RuleFor(x => x.End).Must((x, end) => end > x.Start).WithMessage("A break must end after it starts.");
        });

        RuleFor(x => x.Breaks).Custom((breaks, context) =>
        {
            if (breaks is null || breaks.Count == 0)
                return;
            var request = context.InstanceToValidate;
            var ordered = breaks.OrderBy(b => b.Start).ToList();
            if (ordered.Any(b => b.Start < request.CheckIn || b.End > request.CheckOut))
                context.AddFailure("Breaks", "Every break must fall between check-in and check-out.");
            for (var i = 1; i < ordered.Count; i++)
                if (ordered[i].Start < ordered[i - 1].End)
                {
                    context.AddFailure("Breaks", "Breaks cannot overlap.");
                    break;
                }
        });
    }
}
