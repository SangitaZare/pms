namespace Pms.Application.Common;

/// <summary>A failure the caller can understand. The API turns each one into an RFC 7807 problem response.</summary>
public abstract class AppException(string message, int statusCode, string title, string? code = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;

    /// <summary>Stable machine-readable code the Angular app can branch on, e.g. "account_locked".</summary>
    public string? Code { get; } = code;
}

public sealed class ValidationAppException : AppException
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ValidationAppException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.", 400, "Validation failed") => Errors = errors;

    public ValidationAppException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = [message] }) { }
}

public sealed class UnauthorizedAppException(string message, string? code = null)
    : AppException(message, 401, "Unauthorized", code);

public sealed class ForbiddenException(string message, string? code = null)
    : AppException(message, 403, "Forbidden", code);

public sealed class NotFoundException(string message)
    : AppException(message, 404, "Not found");

public sealed class ConflictException(string message)
    : AppException(message, 409, "Conflict");

/// <summary>The request is well-formed but breaks a business rule (e.g. overlapping leave).</summary>
public sealed class BusinessRuleException(string message, string? code = null)
    : AppException(message, 422, "Business rule violated", code);

public sealed class LockedException(string message)
    : AppException(message, 423, "Account locked", "account_locked");
