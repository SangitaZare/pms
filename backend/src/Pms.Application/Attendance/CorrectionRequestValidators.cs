using FluentValidation;

namespace Pms.Application.Attendance;

public class CreateCorrectionRequestValidator : AbstractValidator<CreateCorrectionRequest>
{
    /// <summary>A little shorter than the 500 a HR correction allows: the reason is stored as "Employee request: ...".</summary>
    public const int MaxReasonLength = 400;

    public CreateCorrectionRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.AttendanceRecordId).GreaterThan(0).WithMessage("Choose the day to correct.");

        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("A reason is required.")
            .Must(r => r.Trim().Length >= 10).WithMessage("Give a reason of at least 10 characters.")
            .Must(r => r.Trim().Length <= MaxReasonLength).WithMessage($"The reason can be at most {MaxReasonLength} characters.");

        RuleFor(x => x.CheckIn).Must(d => d != default).WithMessage("Check-in time is required.");
        RuleFor(x => x.CheckOut).Must(d => d != default).WithMessage("Check-out time is required.");

        RuleFor(x => x.CheckOut)
            .Must((x, checkOut) => checkOut > x.CheckIn).WithMessage("Check-out must be after check-in.")
            .Must((x, checkOut) => checkOut - x.CheckIn <= TimeSpan.FromHours(24)).WithMessage("A day cannot be longer than 24 hours.")
            .Must(checkOut => checkOut <= clock.GetUtcNow().AddMinutes(1)).WithMessage("Check-out cannot be in the future.")
            .When(x => x.CheckIn != default && x.CheckOut != default);
    }
}

public class CorrectionRequestListQueryValidator : AbstractValidator<CorrectionRequestListQuery>
{
    public CorrectionRequestListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Page starts at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status.HasValue).WithMessage("Unknown status.");
    }
}

public class ReviewCorrectionRequestValidator : AbstractValidator<ReviewCorrectionRequest>
{
    public ReviewCorrectionRequestValidator() =>
        RuleFor(x => x.Comment).Must(c => c is null || c.Trim().Length <= 500).WithMessage("The comment can be at most 500 characters.");
}
