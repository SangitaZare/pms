using FluentValidation;

namespace Pms.Application.Calendar;

public class CalendarQueryValidator : AbstractValidator<CalendarQuery>
{
    public const int MaxDays = 93;

    public CalendarQueryValidator()
    {
        RuleFor(x => x.From).Must(d => d != default).WithMessage("Choose a start date.");
        RuleFor(x => x.To).Cascade(CascadeMode.Stop)
            .Must(d => d != default).WithMessage("Choose an end date.")
            .Must((q, to) => q.From == default || to >= q.From).WithMessage("The end date must be on or after the start date.")
            .Must((q, to) => q.From == default || to.DayNumber - q.From.DayNumber < MaxDays).WithMessage($"Choose a range of at most {MaxDays} days.");
    }
}

public class SaveCalendarEventRequestValidator : AbstractValidator<SaveCalendarEventRequest>
{
    public const int MaxDays = 60;

    public SaveCalendarEventRequestValidator()
    {
        RuleFor(x => x.Title).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Title is required.")
            .Must(t => t.Trim().Length >= 3).WithMessage("Title must be at least 3 characters.")
            .Must(t => t.Trim().Length <= 100).WithMessage("Title can be at most 100 characters.");

        RuleFor(x => x.Type).IsInEnum().WithMessage("Choose Holiday or Event.");

        RuleFor(x => x.StartDate).Cascade(CascadeMode.Stop)
            .Must(d => d != default).WithMessage("Start date is required.")
            .Must(d => d.Year is >= 2000 and <= 2100).WithMessage("Enter a date between 2000 and 2100.");

        RuleFor(x => x.EndDate).Cascade(CascadeMode.Stop)
            .Must(d => d != default).WithMessage("End date is required.")
            .Must((x, end) => x.StartDate == default || end >= x.StartDate).WithMessage("End date must be on or after the start date.")
            .Must((x, end) => x.StartDate == default || end.DayNumber - x.StartDate.DayNumber < MaxDays)
            .WithMessage($"A holiday or event can last at most {MaxDays} days.");

        RuleFor(x => x.Description).Must(d => d is null || d.Trim().Length <= 1000)
            .WithMessage("Description can be at most 1000 characters.");
    }
}
