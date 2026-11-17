using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pms.Application.Auth;
using Pms.Application.Common;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Identity;

public class AuthService(
    UserManager<ApplicationUser> users,
    PmsDbContext db,
    ITokenService tokens,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock,
    ILogger<AuthService> log) : IAuthService
{
    private const string InvalidCredentials = "Invalid email or password.";

    /// <summary>A refresh token replaced this recently is treated as a harmless double-submit (two tabs), not theft.</summary>
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(10);

    private readonly JwtOptions _jwt = jwtOptions.Value;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            log.LogWarning("Login failed: unknown email {Email}", request.Email.Trim());
            throw new UnauthorizedAppException(InvalidCredentials);
        }

        if (await users.IsLockedOutAsync(user))
            throw LockedFor(user);

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user); // the 5th miss locks the account
            log.LogWarning("Login failed: wrong password for user {UserId}", user.Id);
            if (await users.IsLockedOutAsync(user))
                throw LockedFor(user);
            throw new UnauthorizedAppException(InvalidCredentials);
        }

        await users.ResetAccessFailedCountAsync(user);

        var employee = await LoadEmployeeAsync(user.Id, ct);
        if (employee is null || !employee.IsActive)
            throw new ForbiddenException("Your account is inactive. Please contact HR.", "account_inactive");

        return await IssueAsync(user, employee, ct);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var hash = tokens.Hash(request.RefreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null)
            throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");

        var now = Now;
        if (stored.RevokedAtUtc is not null)
        {
            // Only a token that was already rotated and then replayed signals theft. A token ended by logout or a
            // password change has no replacement; a stale tab presenting it must not end the user's new session.
            var rotated = stored.ReplacedByTokenHash is not null;
            var raced = now - stored.RevokedAtUtc.Value <= ReuseGrace; // two tabs refreshing at once
            if (rotated && !raced)
            {
                log.LogWarning("Refresh token reuse detected for user {UserId}; revoking all sessions", stored.UserId);
                await RevokeAllAsync(stored.UserId, ct);
            }
            throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");
        }

        if (stored.ExpiresAtUtc <= now)
            throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");

        var user = await users.FindByIdAsync(stored.UserId);
        var employee = user is null ? null : await LoadEmployeeAsync(user.Id, ct);
        if (user is null || employee is null || !employee.IsActive || await users.IsLockedOutAsync(user))
        {
            await RevokeAllAsync(stored.UserId, ct);
            throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");
        }

        var response = await IssueAsync(user, employee, ct, save: false);
        stored.RevokedAtUtc = now;
        stored.ReplacedByTokenHash = tokens.Hash(response.RefreshToken);
        await db.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(string userId, string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return;

        var hash = tokens.Hash(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);
        if (stored is { RevokedAtUtc: null })
        {
            stored.RevokedAtUtc = Now;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<AuthResponse> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId)
            ?? throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");
        var employee = await LoadEmployeeAsync(user.Id, ct);
        if (employee is null || !employee.IsActive)
            throw new ForbiddenException("Your account is inactive. Please contact HR.", "account_inactive");

        if (await users.IsLockedOutAsync(user))
            throw LockedFor(user);

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
            {
                // Guessing the current password through this endpoint counts toward the same lockout as login.
                await users.AccessFailedAsync(user);
                if (await users.IsLockedOutAsync(user))
                    throw LockedFor(user);
                throw new ValidationAppException("currentPassword", "Current password is incorrect.");
            }
            throw new ValidationAppException("newPassword", string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        user.MustChangePassword = false;
        await users.UpdateAsync(user);

        // Every other session signed in with the old password ends here.
        await RevokeAllAsync(user.Id, ct);
        log.LogInformation("Password changed for user {UserId}", user.Id);
        return await IssueAsync(user, employee, ct);
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId)
            ?? throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");
        var employee = await LoadEmployeeAsync(user.Id, ct)
            ?? throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");
        return ToDto(user, employee, await RoleOfAsync(user), await PhotoVersionAsync(employee.Id, ct));
    }

    private Task<Employee?> LoadEmployeeAsync(string userId, CancellationToken ct) =>
        db.Employees.Include(e => e.Department).SingleOrDefaultAsync(e => e.UserId == userId, ct);

    private async Task<string> RoleOfAsync(ApplicationUser user) =>
        (await users.GetRolesAsync(user)).FirstOrDefault() ?? Roles.Employee;

    private async Task<AuthResponse> IssueAsync(ApplicationUser user, Employee employee, CancellationToken ct, bool save = true)
    {
        var role = await RoleOfAsync(user);
        var (access, accessExpires) = tokens.CreateAccessToken(user, employee, role);

        var refresh = tokens.GenerateRefreshToken();
        var refreshExpires = Now.AddDays(_jwt.RefreshTokenDays);
        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = tokens.Hash(refresh), ExpiresAtUtc = refreshExpires });
        if (save)
            await db.SaveChangesAsync(ct);

        return new AuthResponse(access, accessExpires, refresh, refreshExpires, ToDto(user, employee, role, await PhotoVersionAsync(employee.Id, ct)));
    }

    private async Task RevokeAllAsync(string userId, CancellationToken ct)
    {
        var now = Now;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var token in active)
            token.RevokedAtUtc = now;
        await db.SaveChangesAsync(ct);
    }

    private LockedException LockedFor(ApplicationUser user)
    {
        var minutes = user.LockoutEnd is { } end ? Math.Max(1, (int)Math.Ceiling((end - clock.GetUtcNow()).TotalMinutes)) : 15;
        return new LockedException($"Too many failed attempts. Try again in {minutes} minute(s) or ask HR to unlock your account.");
    }

    private async Task<long?> PhotoVersionAsync(int employeeId, CancellationToken ct) =>
        Pms.Application.Employees.PhotoVersion.Of(
            await db.EmployeePhotos.AsNoTracking().Where(p => p.EmployeeId == employeeId).Select(p => (DateTime?)p.UpdatedAtUtc).FirstOrDefaultAsync(ct));

    private static CurrentUserDto ToDto(ApplicationUser user, Employee e, string role, long? photoVersion) => new(
        e.Id, e.EmployeeCode, e.Email, e.FirstName, e.LastName, e.FullName, role,
        e.Department?.Name ?? string.Empty, e.Designation, user.MustChangePassword, e.Mobile, e.DateOfBirth, e.DateOfJoining, photoVersion);
}
