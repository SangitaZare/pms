using FluentValidation;

namespace Pms.Application.Auth;

public static class PasswordRules
{
    /// <summary>Password policy from the spec: 8+ characters with upper, lower, digit and special.</summary>
    public static IRuleBuilderOptions<T, string> MustBeStrongPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("Password is required.")
        .MinimumLength(8).WithMessage("Use at least 8 characters.")
        .MaximumLength(128).WithMessage("Use at most 128 characters.")
        .Matches("[A-Z]").WithMessage("Include an uppercase letter.")
        .Matches("[a-z]").WithMessage("Include a lowercase letter.")
        .Matches("[0-9]").WithMessage("Include a number.")
        .Matches("[^a-zA-Z0-9]").WithMessage("Include a special character.");
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Email is required.")
            .MaximumLength(256)
            .EmailAddress().WithMessage("Enter a valid email address.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Password is required.")
            .MaximumLength(128);
    }
}

public class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Refresh token is required.").MaximumLength(512);
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("Current password is required.");
        RuleFor(x => x.NewPassword).MustBeStrongPassword()
            .NotEqual(x => x.CurrentPassword).WithMessage("New password must be different from the current one.");
        RuleFor(x => x.ConfirmPassword).Equal(x => x.NewPassword).WithMessage("Passwords do not match.");
    }
}
