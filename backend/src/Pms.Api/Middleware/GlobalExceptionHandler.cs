using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Common;

namespace Pms.Api.Middleware;

/// <summary>One error shape for the whole API (RFC 7807). Users get clear messages; details stay in the server log.</summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails problem;

        switch (exception)
        {
            case ValidationAppException v:
                problem = new ValidationProblemDetails(v.Errors.ToDictionary(e => ToCamel(e.Key), e => e.Value))
                {
                    Status = v.StatusCode,
                    Title = v.Title,
                    Detail = v.Message
                };
                break;

            case AppException app:
                problem = new ProblemDetails { Status = app.StatusCode, Title = app.Title, Detail = app.Message };
                if (app.Code is not null)
                    problem.Extensions["code"] = app.Code;
                foreach (var (key, value) in app.Details)
                    problem.Extensions[key] = value;
                break;

            case Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException:
                // Safety net for any save that lost a race with another request.
                problem = new ProblemDetails
                {
                    Status = 409,
                    Title = "Conflict",
                    Detail = "This was just changed by someone else. Please refresh and try again."
                };
                problem.Extensions["code"] = "concurrent_update";
                break;

            case OperationCanceledException when context.RequestAborted.IsCancellationRequested:
                return true; // the client went away; nothing to answer

            case BadHttpRequestException:
                problem = new ProblemDetails { Status = 400, Title = "Bad request", Detail = "The request could not be read." };
                break;

            default:
                log.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
                problem = new ProblemDetails
                {
                    Status = 500,
                    Title = "Something went wrong",
                    Detail = "An unexpected error occurred. Please try again, or contact support if it continues."
                };
                break;
        }

        problem.Extensions["traceId"] = context.TraceIdentifier;
        context.Response.StatusCode = problem.Status ?? 500;
        // Pass the runtime type so ValidationProblemDetails keeps its "errors" dictionary.
        await context.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, "application/problem+json", ct);
        return true;
    }

    private static string ToCamel(string key) =>
        string.IsNullOrEmpty(key) ? key : char.ToLowerInvariant(key[0]) + key[1..];
}
