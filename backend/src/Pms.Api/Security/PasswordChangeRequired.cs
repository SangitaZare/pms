using Pms.Application.Common;

namespace Pms.Api.Security;

/// <summary>Marks an endpoint that a user who still holds a temporary password may call (change password, me, logout).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowPasswordChangeRequiredAttribute : Attribute;

/// <summary>
/// Server-side half of "forced change at first login": until the password is replaced,
/// every endpoint except the ones marked above answers 403 with code password_change_required.
/// </summary>
public class PasswordChangeRequiredMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var mustChange = context.User.Identity?.IsAuthenticated == true
            && context.User.FindFirst(PmsClaims.MustChangePassword)?.Value == "true";

        if (mustChange && context.GetEndpoint()?.Metadata.GetMetadata<AllowPasswordChangeRequiredAttribute>() is null)
        {
            var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Password change required",
                Detail = "Change your temporary password before continuing."
            };
            problem.Extensions["code"] = "password_change_required";
            context.Response.StatusCode = problem.Status.Value;
            await context.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
            return;
        }

        await next(context);
    }
}
