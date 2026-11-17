namespace Pms.Application.Employees;

public enum EmployeeStatusFilter
{
    All,
    Active,
    Inactive
}

public record EmployeeListQuery(
    string? Search = null,
    int? DepartmentId = null,
    EmployeeStatusFilter Status = EmployeeStatusFilter.All,
    int Page = 1,
    int PageSize = 20);

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

/// <summary>Used for both create (POST) and update (PUT); the employee code and login are never sent by the client.</summary>
public record SaveEmployeeRequest(
    string FirstName,
    string LastName,
    string Email,
    string Mobile,
    int DepartmentId,
    string Designation,
    DateOnly DateOfJoining,
    DateOnly DateOfBirth,
    string Role);

public record SetEmployeeStatusRequest(bool IsActive);

public record EmployeeDto(
    int Id,
    string EmployeeCode,
    string FirstName,
    string LastName,
    string FullName,
    string Email,
    string Mobile,
    int DepartmentId,
    string Department,
    string Designation,
    DateOnly DateOfJoining,
    DateOnly DateOfBirth,
    string Role,
    bool IsActive,
    bool IsLocked,
    bool MustChangePassword,
    long? PhotoVersion = null);

/// <summary>The temporary password is shown to HR exactly once and is never stored in readable form.</summary>
public record CreateEmployeeResponse(EmployeeDto Employee, string TemporaryPassword);

public record ResetPasswordResponse(string TemporaryPassword);

public record DepartmentDto(int Id, string Name);
