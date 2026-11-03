using System.Text.RegularExpressions;
using FluentValidation;
using Pms.Domain.Common;
using Pms.Domain.Rules;

namespace Pms.Application.Employees;

public static partial class EmployeeText
{
    /// <summary>Indian mobile: 10 digits starting 6-9. Spaces and hyphens typed for readability are ignored.</summary>
    public static string NormalizeMobile(string? mobile) =>
        new string((mobile ?? string.Empty).Where(c => c is not (' ' or '-')).ToArray());

    public static string Squash(string? value) => MultipleSpaces().Replace((value ?? string.Empty).Trim(), " ");

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultipleSpaces();
}

public class SaveEmployeeRequestValidator : AbstractValidator<SaveEmployeeRequest>
{
    // 2-50 letters with spaces, dots and apostrophes allowed (O'Brien, A. K. Rao).
    private static readonly Regex NamePattern = new(@"^(?=(?:.*\p{L}){2})[\p{L} .']+$", RegexOptions.Compiled);
    private static readonly Regex MobilePattern = new(@"^[6-9]\d{9}$", RegexOptions.Compiled);

    public SaveEmployeeRequestValidator(TimeProvider clock)
    {
        // "Today" is the IST calendar date, matching how the rest of the app reads dates.
        DateOnly Today() => IstTime.ToIstDate(clock.GetUtcNow().UtcDateTime);

        RuleFor(x => x.FirstName).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("First name is required.")
            .Must(v => EmployeeText.Squash(v).Length is >= 2 and <= 50).WithMessage("First name must be 2-50 characters.")
            .Must(v => NamePattern.IsMatch(EmployeeText.Squash(v))).WithMessage("Use letters, spaces, dots or apostrophes only.");

        RuleFor(x => x.LastName).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Last name is required.")
            .Must(v => EmployeeText.Squash(v).Length is >= 2 and <= 50).WithMessage("Last name must be 2-50 characters.")
            .Must(v => NamePattern.IsMatch(EmployeeText.Squash(v))).WithMessage("Use letters, spaces, dots or apostrophes only.");

        RuleFor(x => x.Email).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email is required.")
            .MaximumLength(256).WithMessage("Email is too long.")
            .EmailAddress().WithMessage("Enter a valid email address.");

        RuleFor(x => x.Mobile).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Mobile number is required.")
            .Must(v => MobilePattern.IsMatch(EmployeeText.NormalizeMobile(v)))
            .WithMessage("Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.");

        RuleFor(x => x.DepartmentId).GreaterThan(0).WithMessage("Choose a department.");

        RuleFor(x => x.Designation).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Designation is required.")
            .Must(v => EmployeeText.Squash(v).Length is >= 2 and <= 100).WithMessage("Designation must be 2-100 characters.");

        RuleFor(x => x.DateOfJoining)
            .Must(d => d != default).WithMessage("Date of joining is required.")
            .Must(d => d <= Today().AddDays(30)).WithMessage("Date of joining cannot be more than 30 days in the future.");

        RuleFor(x => x.DateOfBirth).Cascade(CascadeMode.Stop)
            .Must(d => d != default).WithMessage("Date of birth is required.")
            .Must(d => d <= Today().AddYears(-18)).WithMessage("Employee must be at least 18 years old.")
            .Must(d => d >= Today().AddYears(-100)).WithMessage("Enter a valid date of birth.");

        RuleFor(x => x.Role)
            .Must(r => r is Roles.Employee or Roles.HR or Roles.Admin).WithMessage("Role must be Employee or HR.");
    }
}

public class EmployeeListQueryValidator : AbstractValidator<EmployeeListQuery>
{
    public EmployeeListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Page starts at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("Page size must be between 1 and 100.");
        RuleFor(x => x.Search).MaximumLength(100).WithMessage("Search text is too long.");
        RuleFor(x => x.Status).IsInEnum().WithMessage("Status must be All, Active or Inactive.");
    }
}
