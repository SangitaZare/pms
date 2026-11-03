namespace Pms.Application.Auth;

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);

    /// <summary>Swaps a refresh token for a new pair. The old token stops working immediately.</summary>
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);

    /// <summary>Revokes the given refresh token. Safe to call twice.</summary>
    Task LogoutAsync(string userId, string? refreshToken, CancellationToken ct = default);

    /// <summary>Changes the password, ends every other session and returns a fresh pair.</summary>
    Task<AuthResponse> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct = default);

    Task<CurrentUserDto> GetCurrentUserAsync(string userId, CancellationToken ct = default);
}
