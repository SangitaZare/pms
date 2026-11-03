namespace Pms.Application.Employees;

public interface IEmployeeService
{
    Task<PagedResult<EmployeeDto>> ListAsync(EmployeeListQuery query, CancellationToken ct = default);
    Task<EmployeeDto> GetAsync(int id, CancellationToken ct = default);

    /// <summary>Creates the employee and their login. Only an Admin may create an HR account.</summary>
    Task<CreateEmployeeResponse> CreateAsync(SaveEmployeeRequest request, CancellationToken ct = default);

    Task<EmployeeDto> UpdateAsync(int id, SaveEmployeeRequest request, CancellationToken ct = default);

    /// <summary>Deactivating also ends the employee's sessions. History is kept.</summary>
    Task<EmployeeDto> SetStatusAsync(int id, bool isActive, CancellationToken ct = default);

    /// <summary>New temporary password; the employee must change it at next login.</summary>
    Task<ResetPasswordResponse> ResetPasswordAsync(int id, CancellationToken ct = default);

    Task<EmployeeDto> UnlockAsync(int id, CancellationToken ct = default);
}

public interface IDepartmentService
{
    Task<IReadOnlyList<DepartmentDto>> ListAsync(CancellationToken ct = default);
}
