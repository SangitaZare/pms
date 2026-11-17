namespace Pms.Application.Auth;

public record LoginRequest(string Email, string Password);

public record RefreshRequest(string RefreshToken);

public record LogoutRequest(string? RefreshToken);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmPassword);

public record CurrentUserDto(
    int EmployeeId,
    string EmployeeCode,
    string Email,
    string FirstName,
    string LastName,
    string FullName,
    string Role,
    string Department,
    string Designation,
    bool MustChangePassword,
    string Mobile,
    DateOnly DateOfBirth,
    DateOnly DateOfJoining,
    long? PhotoVersion = null);

public record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    CurrentUserDto User);
