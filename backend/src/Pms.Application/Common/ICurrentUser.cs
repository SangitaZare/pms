namespace Pms.Application.Common;

/// <summary>The signed-in caller, read from the validated JWT.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    string UserId { get; }
    int EmployeeId { get; }
    string Role { get; }
    bool IsInRole(string role);
}

/// <summary>Custom JWT claim names.</summary>
public static class PmsClaims
{
    public const string EmployeeId = "eid";

    /// <summary>"true" while the user still has to replace a temporary password.</summary>
    public const string MustChangePassword = "mcp";
}
