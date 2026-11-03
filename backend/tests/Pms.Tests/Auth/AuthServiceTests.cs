using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pms.Application.Auth;
using Pms.Application.Common;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Infrastructure;
using Pms.Infrastructure.Identity;
using Pms.Infrastructure.Persistence;

namespace Pms.Tests.Auth;

public class AuthServiceTests : IDisposable
{
    private const string Email = "rahul.patil@company.com";
    private const string Password = "Temp@1234";

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly PmsDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 11, 3, 4, 0, 0, TimeSpan.Zero));
    private readonly AuthService _auth;
    private readonly TokenService _tokens;
    private ApplicationUser _user = null!;
    private Employee _employee = null!;

    public AuthServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PmsDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddPmsIdentity();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<PmsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var jwt = Options.Create(new JwtOptions { Key = new string('k', 40) });
        _tokens = new TokenService(jwt, _clock);
        _auth = new AuthService(_users, _db, _tokens, jwt, _clock, NullLogger<AuthService>.Instance);
        SeedUser().GetAwaiter().GetResult();
    }

    private async Task SeedUser(bool active = true, bool mustChange = true)
    {
        _user = new ApplicationUser { UserName = Email, Email = Email, MustChangePassword = mustChange };
        var created = await _users.CreateAsync(_user, Password);
        Assert.True(created.Succeeded, string.Join(";", created.Errors.Select(e => e.Description)));

        var department = new Department { Name = "Engineering" };
        _db.Departments.Add(department);
        _employee = new Employee
        {
            UserId = _user.Id, EmployeeCode = "EMP0014", FirstName = "Rahul", LastName = "Patil", Email = Email,
            Mobile = "9876543210", Department = department, Designation = "Software Engineer",
            DateOfJoining = new DateOnly(2023, 6, 12), DateOfBirth = new DateOnly(1997, 2, 4), IsActive = active
        };
        _db.Employees.Add(_employee);
        await _db.SaveChangesAsync();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public async Task Login_returns_tokens_and_profile()
    {
        var response = await _auth.LoginAsync(new LoginRequest(Email, Password));

        Assert.False(string.IsNullOrEmpty(response.AccessToken));
        Assert.Equal("EMP0014", response.User.EmployeeCode);
        Assert.Equal("Engineering", response.User.Department);
        Assert.True(response.User.MustChangePassword);
        Assert.Equal(_clock.UtcNow.UtcDateTime.AddDays(7), response.RefreshTokenExpiresAtUtc);
    }

    [Fact]
    public async Task The_profile_carries_the_details_the_profile_screen_shows()
    {
        var me = await _auth.GetCurrentUserAsync(_user.Id);

        Assert.Equal("9876543210", me.Mobile);
        Assert.Equal(new DateOnly(1997, 2, 4), me.DateOfBirth);
        Assert.Equal(new DateOnly(2023, 6, 12), me.DateOfJoining);
    }

    [Fact]
    public async Task Login_stores_only_a_hash_of_the_refresh_token()
    {
        var response = await _auth.LoginAsync(new LoginRequest(Email, Password));

        var stored = await _db.RefreshTokens.SingleAsync();
        Assert.NotEqual(response.RefreshToken, stored.TokenHash);
        Assert.Equal(_tokens.Hash(response.RefreshToken), stored.TokenHash);
    }

    [Theory]
    [InlineData("RAHUL.PATIL@COMPANY.COM")]
    [InlineData("  rahul.patil@company.com  ")]
    public async Task Login_ignores_email_case_and_padding(string email)
    {
        var response = await _auth.LoginAsync(new LoginRequest(email, Password));
        Assert.Equal(Email, response.User.Email);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_give_the_same_message()
    {
        var wrong = await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.LoginAsync(new LoginRequest(Email, "Wrong@1234")));
        var unknown = await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.LoginAsync(new LoginRequest("nobody@company.com", "Wrong@1234")));
        Assert.Equal(wrong.Message, unknown.Message);
    }

    [Fact]
    public async Task Five_wrong_attempts_lock_the_account_even_for_the_right_password()
    {
        for (var i = 1; i <= 4; i++)
            await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.LoginAsync(new LoginRequest(Email, "Wrong@1234")));

        await Assert.ThrowsAsync<LockedException>(() => _auth.LoginAsync(new LoginRequest(Email, "Wrong@1234")));
        await Assert.ThrowsAsync<LockedException>(() => _auth.LoginAsync(new LoginRequest(Email, Password)));
    }

    [Fact]
    public async Task A_successful_login_resets_the_failed_attempt_count()
    {
        for (var i = 1; i <= 4; i++)
            await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.LoginAsync(new LoginRequest(Email, "Wrong@1234")));
        await _auth.LoginAsync(new LoginRequest(Email, Password));

        // Four more misses would lock the account if the counter had not been reset.
        for (var i = 1; i <= 4; i++)
            await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.LoginAsync(new LoginRequest(Email, "Wrong@1234")));
    }

    [Fact]
    public async Task Inactive_employee_cannot_log_in()
    {
        _employee.IsActive = false;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ForbiddenException>(() => _auth.LoginAsync(new LoginRequest(Email, Password)));
        Assert.Equal("account_inactive", ex.Code);
    }

    [Fact]
    public async Task Refresh_rotates_the_token()
    {
        var first = await _auth.LoginAsync(new LoginRequest(Email, Password));
        var second = await _auth.RefreshAsync(new RefreshRequest(first.RefreshToken));

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(first.RefreshToken)));
    }

    [Fact]
    public async Task Replaying_a_rotated_token_inside_the_grace_window_keeps_the_new_session()
    {
        var first = await _auth.LoginAsync(new LoginRequest(Email, Password));
        var second = await _auth.RefreshAsync(new RefreshRequest(first.RefreshToken));

        _clock.Advance(TimeSpan.FromSeconds(3)); // second browser tab arrives a moment later
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(first.RefreshToken)));

        var third = await _auth.RefreshAsync(new RefreshRequest(second.RefreshToken));
        Assert.NotNull(third);
    }

    [Fact]
    public async Task Replaying_a_rotated_token_later_revokes_every_session()
    {
        var first = await _auth.LoginAsync(new LoginRequest(Email, Password));
        var second = await _auth.RefreshAsync(new RefreshRequest(first.RefreshToken));

        _clock.Advance(TimeSpan.FromMinutes(1));
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(first.RefreshToken)));
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(second.RefreshToken)));
    }

    [Fact]
    public async Task A_logged_out_token_does_not_end_the_users_other_sessions()
    {
        var laptop = await _auth.LoginAsync(new LoginRequest(Email, Password));
        var phone = await _auth.LoginAsync(new LoginRequest(Email, Password));
        await _auth.LogoutAsync(_user.Id, laptop.RefreshToken);

        _clock.Advance(TimeSpan.FromMinutes(5));
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(laptop.RefreshToken)));
        Assert.NotNull(await _auth.RefreshAsync(new RefreshRequest(phone.RefreshToken)));
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        var response = await _auth.LoginAsync(new LoginRequest(Email, Password));
        _clock.Advance(TimeSpan.FromDays(7).Add(TimeSpan.FromSeconds(1)));

        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(response.RefreshToken)));
    }

    [Fact]
    public async Task Refresh_is_refused_once_the_employee_is_deactivated()
    {
        var response = await _auth.LoginAsync(new LoginRequest(Email, Password));
        _employee.IsActive = false;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(response.RefreshToken)));
    }

    [Fact]
    public async Task Logout_is_idempotent_and_ignores_another_users_token()
    {
        var response = await _auth.LoginAsync(new LoginRequest(Email, Password));

        await _auth.LogoutAsync("someone-else", response.RefreshToken);
        Assert.NotNull(await _auth.RefreshAsync(new RefreshRequest(response.RefreshToken))); // still valid

        await _auth.LogoutAsync(_user.Id, null);
        await _auth.LogoutAsync(_user.Id, "  ");
    }

    [Fact]
    public async Task Change_password_clears_the_flag_ends_old_sessions_and_issues_new_tokens()
    {
        var old = await _auth.LoginAsync(new LoginRequest(Email, Password));

        var fresh = await _auth.ChangePasswordAsync(_user.Id, new ChangePasswordRequest(Password, "NewPass@2026", "NewPass@2026"));

        Assert.False(fresh.User.MustChangePassword);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.RefreshAsync(new RefreshRequest(old.RefreshToken)));
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _auth.LoginAsync(new LoginRequest(Email, Password)));
        Assert.NotNull(await _auth.LoginAsync(new LoginRequest(Email, "NewPass@2026")));
    }

    [Fact]
    public async Task Change_password_rejects_a_wrong_current_password_on_the_right_field()
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() =>
            _auth.ChangePasswordAsync(_user.Id, new ChangePasswordRequest("Nope@1234", "NewPass@2026", "NewPass@2026")));
        Assert.Contains("currentPassword", ex.Errors.Keys);
    }

    [Fact]
    public async Task Guessing_the_current_password_repeatedly_locks_the_account()
    {
        var wrong = new ChangePasswordRequest("Nope@1234", "NewPass@2026", "NewPass@2026");
        for (var i = 1; i <= 4; i++)
            await Assert.ThrowsAsync<ValidationAppException>(() => _auth.ChangePasswordAsync(_user.Id, wrong));

        await Assert.ThrowsAsync<LockedException>(() => _auth.ChangePasswordAsync(_user.Id, wrong));
        await Assert.ThrowsAsync<LockedException>(() => _auth.LoginAsync(new LoginRequest(Email, Password)));
    }

    [Fact]
    public async Task Change_password_rejects_a_weak_password()
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() =>
            _auth.ChangePasswordAsync(_user.Id, new ChangePasswordRequest(Password, "weakpass", "weakpass")));
        Assert.Contains("newPassword", ex.Errors.Keys);
    }

    [Fact]
    public async Task Access_token_carries_the_claims_the_api_relies_on()
    {
        var (token, expires) = _tokens.CreateAccessToken(_user, _employee, Roles.HR);

        var payload = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(token);
        Assert.Equal(_user.Id, payload.Subject);
        Assert.Equal(Roles.HR, payload.GetClaim("role").Value);
        Assert.Equal(_employee.Id.ToString(), payload.GetClaim(PmsClaims.EmployeeId).Value);
        Assert.Equal("true", payload.GetClaim(PmsClaims.MustChangePassword).Value);
        Assert.Equal(_clock.UtcNow.UtcDateTime.AddMinutes(30), expires);
    }

    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; private set; } = start;
        public override DateTimeOffset GetUtcNow() => UtcNow;
        public void Advance(TimeSpan by) => UtcNow += by;
    }
}
