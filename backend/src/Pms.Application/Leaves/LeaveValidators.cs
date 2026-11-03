using FluentValidation;

namespace Pms.Application.Leaves;

public class ApplyLeaveRequestValidator : AbstractValidator<ApplyLeaveRequest>
{
    public ApplyLeaveRequestValidator()
    {
        RuleFor(x => x.LeaveTypeId).GreaterThan(0).WithMessage("Choose a leave type.");
        RuleFor(x => x.FromDate).Must(d => d != default).WithMessage("Choose a from date.");
        RuleFor(x => x.ToDate).Cascade(CascadeMode.Stop)
            .Must(d => d != default).WithMessage("Choose a to date.")
            .Must((x, to) => x.FromDate == default || to >= x.FromDate).WithMessage("The to date must be on or after the from date.");

        When(x => x.IsHalfDay, () =>
        {
            RuleFor(x => x.ToDate).Must((x, to) => to == x.FromDate)
                .WithMessage("A half day needs the same from and to date.");
            RuleFor(x => x.HalfDaySession).NotNull().WithMessage("Choose first half or second half.")
                .IsInEnum().WithMessage("Choose first half or second half.");
        });

        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("A reason is required.")
            .Must(r => r.Trim().Length >= 10).WithMessage("Give a reason of at least 10 characters.")
            .Must(r => r.Trim().Length <= 500).WithMessage("The reason can be at most 500 characters.");
    }
}

public class CalculateLeaveRequestValidator : AbstractValidator<CalculateLeaveRequest>
{
    public const int MaxRangeDays = 366;

    public CalculateLeaveRequestValidator()
    {
        RuleFor(x => x.From).Must(d => d != default).WithMessage("Choose a from date.");
        RuleFor(x => x.To).Cascade(CascadeMode.Stop)
            .Must(d => d != default).WithMessage("Choose a to date.")
            .Must((x, to) => x.From == default || to >= x.From).WithMessage("The to date must be on or after the from date.")
            .Must((x, to) => x.From == default || to.DayNumber - x.From.DayNumber < MaxRangeDays).WithMessage("Choose a range of at most a year.");
    }
}

/// <summary>Reject needs a comment; approve and revoke can carry an optional one.</summary>
public class ReviewLeaveRequestValidator : AbstractValidator<ReviewLeaveRequest>
{
    public ReviewLeaveRequestValidator() =>
        RuleFor(x => x.Comment).Must(c => c is null || c.Trim().Length <= 500)
            .WithMessage("The comment can be at most 500 characters.");
}

public class LeaveListQueryValidator : AbstractValidator<LeaveListQuery>
{
    public LeaveListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Page starts at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status.HasValue).WithMessage("Unknown status.");
    }
}

public class UpdateLeaveTypeRequestValidator : AbstractValidator<UpdateLeaveTypeRequest>
{
    public UpdateLeaveTypeRequestValidator()
    {
        RuleFor(x => x.Name).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Name is required.")
            .Must(n => n.Trim().Length is >= 2 and <= 50).WithMessage("Name must be 2-50 characters.");

        When(x => x.IsPaid, () =>
            RuleFor(x => x.AnnualQuota).Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("A paid leave type needs a yearly quota.")
                .Must(q => q >= 0 && q <= 366).WithMessage("The quota must be between 0 and 366 days.")
                .Must(q => q % 0.5m == 0).WithMessage("The quota must be in steps of half a day."));

        RuleFor(x => x.MaxBackDays).InclusiveBetween(0, 30).WithMessage("Back-dating can be 0 to 30 days.");
    }
}
