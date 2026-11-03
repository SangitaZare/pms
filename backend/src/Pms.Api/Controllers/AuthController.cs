using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Pms.Api.Extensions;
using Pms.Api.Security;
using Pms.Application.Auth;
using Pms.Application.Common;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth, ICurrentUser me) : ControllerBase
{
    /// <summary>Email + password → access and refresh tokens.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimitPolicy)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        await auth.LoginAsync(request, ct);

    /// <summary>New tokens from a refresh token. The old one stops working.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimitPolicy)]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct) =>
        await auth.RefreshAsync(request, ct);

    /// <summary>Revokes the refresh token.</summary>
    [HttpPost("logout")]
    [AllowPasswordChangeRequired]
    public async Task<IActionResult> Logout([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] LogoutRequest? request, CancellationToken ct)
    {
        await auth.LogoutAsync(me.UserId, request?.RefreshToken, ct);
        return NoContent();
    }

    /// <summary>Changes the caller's own password and returns a fresh token pair.</summary>
    [HttpPost("change-password")]
    [AllowPasswordChangeRequired]
    [EnableRateLimiting(ApiServiceExtensions.AuthRateLimitPolicy)]
    public async Task<ActionResult<AuthResponse>> ChangePassword(ChangePasswordRequest request, CancellationToken ct) =>
        await auth.ChangePasswordAsync(me.UserId, request, ct);

    /// <summary>Own profile, role and the must-change-password flag.</summary>
    [HttpGet("me")]
    [AllowPasswordChangeRequired]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken ct) =>
        await auth.GetCurrentUserAsync(me.UserId, ct);
}
