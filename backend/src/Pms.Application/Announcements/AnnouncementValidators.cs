using FluentValidation;

namespace Pms.Application.Announcements;

public class AnnouncementQueryValidator : AbstractValidator<AnnouncementQuery>
{
    public const int MaxTake = 100;

    public AnnouncementQueryValidator() =>
        RuleFor(x => x.Take).InclusiveBetween(1, MaxTake).WithMessage($"Ask for between 1 and {MaxTake} announcements.");
}

public class SaveAnnouncementRequestValidator : AbstractValidator<SaveAnnouncementRequest>
{
    public const int MaxBodyLength = 2000;

    public SaveAnnouncementRequestValidator()
    {
        RuleFor(x => x.Title).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Title is required.")
            .Must(t => t.Trim().Length >= 3).WithMessage("Title must be at least 3 characters.")
            .Must(t => t.Trim().Length <= 100).WithMessage("Title can be at most 100 characters.");

        RuleFor(x => x.Body).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Write the announcement.")
            .Must(b => b.Trim().Length <= MaxBodyLength).WithMessage($"The announcement can be at most {MaxBodyLength} characters.");

        // Whether the date is in the past depends on the announcement being edited, so AnnouncementService judges that.
        RuleFor(x => x.ExpiresOn)
            .Must(d => d!.Value.Year <= 2100).WithMessage("Enter a date before 2100.")
            .When(x => x.ExpiresOn.HasValue);
    }
}
