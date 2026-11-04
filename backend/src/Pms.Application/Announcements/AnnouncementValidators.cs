using FluentValidation;
using Pms.Domain.Rules;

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

    public SaveAnnouncementRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.Title).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Title is required.")
            .Must(t => t.Trim().Length >= 3).WithMessage("Title must be at least 3 characters.")
            .Must(t => t.Trim().Length <= 100).WithMessage("Title can be at most 100 characters.");

        RuleFor(x => x.Body).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Write the announcement.")
            .Must(b => b.Trim().Length <= MaxBodyLength).WithMessage($"The announcement can be at most {MaxBodyLength} characters.");

        // Today counts: it is shown through the end of that day. To end one sooner, delete it.
        RuleFor(x => x.ExpiresOn).Cascade(CascadeMode.Stop)
            .Must(d => d!.Value.Year <= 2100).WithMessage("Enter a date before 2100.")
            .Must(d => d!.Value >= IstTime.ToIstDate(clock.GetUtcNow().UtcDateTime)).WithMessage("The last day shown cannot be in the past.")
            .When(x => x.ExpiresOn.HasValue);
    }
}
