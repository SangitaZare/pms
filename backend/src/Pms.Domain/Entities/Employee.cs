using Pms.Domain.Common;

namespace Pms.Domain.Entities;

public class Employee : BaseEntity
{
    /// <summary>Id of the ASP.NET Core Identity user, kept as a string so Domain stays free of Identity.</summary>
    public string UserId { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public int DepartmentId { get; set; }
    public Department? Department { get; set; }
    public string Designation { get; set; } = string.Empty;
    public DateOnly DateOfJoining { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Concurrency token. Applying for leave touches the employee row, so two simultaneous applications by the same person cannot both pass the balance check.</summary>
    public byte[] RowVersion { get; set; } = [];

    public string FullName => $"{FirstName} {LastName}";
}
