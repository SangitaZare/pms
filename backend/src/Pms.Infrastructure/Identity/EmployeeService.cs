using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Identity;

public class EmployeeService(
    PmsDbContext db,
    UserManager<ApplicationUser> users,
    ICurrentUser caller,
    TimeProvider clock,
    ILogger<EmployeeService> log) : IEmployeeService
{
    private const int CodeRetries = 10;


    public async Task<PagedResult<EmployeeDto>> ListAsync(EmployeeListQuery query, CancellationToken ct = default)
    {
        var rows = Rows();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLower();
            rows = rows.Where(r =>
                (r.Employee.FirstName + " " + r.Employee.LastName).ToLower().Contains(term) ||
                r.Employee.EmployeeCode.ToLower().Contains(term) ||
                r.Employee.Email.ToLower().Contains(term));
        }

        if (query.DepartmentId is { } departmentId)
            rows = rows.Where(r => r.Employee.DepartmentId == departmentId);

        rows = query.Status switch
        {
            EmployeeStatusFilter.Active => rows.Where(r => r.Employee.IsActive),
            EmployeeStatusFilter.Inactive => rows.Where(r => !r.Employee.IsActive),
            _ => rows
        };

        var total = await rows.CountAsync(ct);
        var now = clock.GetUtcNow();
        var page = await rows
            .OrderBy(r => r.Employee.FirstName).ThenBy(r => r.Employee.LastName).ThenBy(r => r.Employee.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(ct);

        return new PagedResult<EmployeeDto>(page.Select(r => r.ToDto(now)).ToList(), total, query.Page, query.PageSize);
    }

    public async Task<EmployeeDto> GetAsync(int id, CancellationToken ct = default) =>
        (await Rows().SingleOrDefaultAsync(r => r.Employee.Id == id, ct) ?? throw NotFound()).ToDto(clock.GetUtcNow());

    public async Task<CreateEmployeeResponse> CreateAsync(SaveEmployeeRequest request, CancellationToken ct = default)
    {
        if (request.Role == Roles.Admin)
            throw new ValidationAppException("role", "Admin accounts cannot be created here.");
        if (request.Role == Roles.HR && !caller.IsInRole(Roles.Admin))
            throw new ForbiddenException("Only an Admin can create HR accounts.");

        var email = request.Email.Trim().ToLowerInvariant();
        await EnsureEmailFreeAsync(email, exceptEmployeeId: null, ct);
        await RequireDepartmentAsync(request.DepartmentId, currentDepartmentId: null, ct);

        var temporary = TemporaryPassword.Generate();
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, MustChangePassword = true };
        var created = await users.CreateAsync(user, temporary);
        if (!created.Succeeded)
            throw new ValidationAppException("email", "An account with this email already exists.");

        Employee? employee = null;
        try
        {
            await users.AddToRoleAsync(user, request.Role);

            for (var attempt = 1; ; attempt++)
            {
                employee = Build(request, user.Id, email, await NextCodeAsync(ct));
                db.Employees.Add(employee);
                try
                {
                    await db.SaveChangesAsync(ct);
                    break;
                }
                catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, "IX_Employees_EmployeeCode") && attempt < CodeRetries)
                {
                    // Creates running at the same moment can pick the same code; step aside briefly and take the next free one.
                    db.Entry(employee).State = EntityState.Detached;
                    await Task.Delay(Random.Shared.Next(10, 60), ct);
                }
                catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, "IX_Employees_Email"))
                {
                    throw new ValidationAppException("email", "An employee with this email already exists.");
                }
            }
        }
        catch
        {
            // Do not leave a login without a profile behind.
            if (employee is not null)
                db.Entry(employee).State = EntityState.Detached;
            await users.DeleteAsync(user);
            throw;
        }

        log.LogInformation("Employee {Code} created by {CallerEmployeeId}", employee.EmployeeCode, caller.EmployeeId);
        return new CreateEmployeeResponse(await GetAsync(employee.Id, ct), temporary);
    }

    public async Task<EmployeeDto> UpdateAsync(int id, SaveEmployeeRequest request, CancellationToken ct = default)
    {
        var (employee, user, role) = await LoadAsync(id, ct);
        EnsureCanManage(role);

        if (request.Role != role)
        {
            if (!caller.IsInRole(Roles.Admin))
                throw new ForbiddenException("Only an Admin can change a role.");
            if (role == Roles.Admin || request.Role == Roles.Admin)
                throw new BusinessRuleException("The Admin role cannot be assigned or removed here.");
            if (employee.Id == caller.EmployeeId)
                throw new BusinessRuleException("You cannot change your own role.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (email != employee.Email)
            await EnsureEmailFreeAsync(email, employee.Id, ct);
        await RequireDepartmentAsync(request.DepartmentId, employee.DepartmentId, ct);

        if (email != employee.Email)
        {
            // The email is the login ID, so both records change together.
            var renamed = await users.SetUserNameAsync(user, email);
            if (renamed.Succeeded)
                renamed = await users.SetEmailAsync(user, email);
            if (!renamed.Succeeded)
                throw new ValidationAppException("email", "An account with this email already exists.");
        }

        employee.FirstName = EmployeeText.Squash(request.FirstName);
        employee.LastName = EmployeeText.Squash(request.LastName);
        employee.Email = email;
        employee.Mobile = EmployeeText.NormalizeMobile(request.Mobile);
        employee.DepartmentId = request.DepartmentId;
        employee.Designation = EmployeeText.Squash(request.Designation);
        employee.DateOfJoining = request.DateOfJoining;
        employee.DateOfBirth = request.DateOfBirth;
        await db.SaveChangesAsync(ct);

        if (request.Role != role)
        {
            await users.RemoveFromRoleAsync(user, role);
            await users.AddToRoleAsync(user, request.Role);
            await RevokeSessionsAsync(user.Id, ct); // the old role is baked into issued tokens
        }

        return await GetAsync(id, ct);
    }

    public async Task<EmployeeDto> SetStatusAsync(int id, bool isActive, CancellationToken ct = default)
    {
        var (employee, user, role) = await LoadAsync(id, ct);
        EnsureCanManage(role);
        if (!isActive && employee.Id == caller.EmployeeId)
            throw new BusinessRuleException("You cannot deactivate your own account.");

        if (employee.IsActive != isActive)
        {
            employee.IsActive = isActive;
            await db.SaveChangesAsync(ct);
            if (!isActive)
                await RevokeSessionsAsync(user.Id, ct);
            log.LogInformation("Employee {Code} set to {Status} by {CallerEmployeeId}",
                employee.EmployeeCode, isActive ? "active" : "inactive", caller.EmployeeId);
        }

        return await GetAsync(id, ct);
    }

    public async Task<ResetPasswordResponse> ResetPasswordAsync(int id, CancellationToken ct = default)
    {
        var (employee, user, role) = await LoadAsync(id, ct);
        EnsureCanManage(role);
        if (employee.Id == caller.EmployeeId)
            throw new BusinessRuleException("Use Change password to change your own password.");

        var temporary = TemporaryPassword.Generate();
        // One atomic update: new hash, forced change, fresh security stamp and the lockout cleared.
        user.PasswordHash = users.PasswordHasher.HashPassword(user, temporary);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.MustChangePassword = true;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not reset the password: " + string.Join("; ", result.Errors.Select(e => e.Description)));

        await RevokeSessionsAsync(user.Id, ct);
        log.LogInformation("Password reset for {Code} by {CallerEmployeeId}", employee.EmployeeCode, caller.EmployeeId);
        return new ResetPasswordResponse(temporary);
    }

    public async Task<EmployeeDto> UnlockAsync(int id, CancellationToken ct = default)
    {
        var (_, user, role) = await LoadAsync(id, ct);
        EnsureCanManage(role);

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return await GetAsync(id, ct);
    }

    // ---- helpers ----

    // Object-initializer projection (not a constructor) so the filters above can still be translated to SQL.
    private sealed class Row
    {
        public Employee Employee { get; init; } = null!;
        public string Department { get; init; } = string.Empty;
        public string Role { get; init; } = string.Empty;
        public bool MustChangePassword { get; init; }
        public DateTimeOffset? LockoutEnd { get; init; }
        public DateTime? PhotoUpdatedAtUtc { get; init; }

        public EmployeeDto ToDto(DateTimeOffset now) => new(
            Employee.Id, Employee.EmployeeCode, Employee.FirstName, Employee.LastName, Employee.FullName, Employee.Email,
            Employee.Mobile, Employee.DepartmentId, Department, Employee.Designation, Employee.DateOfJoining,
            Employee.DateOfBirth, Role, Employee.IsActive, LockoutEnd > now, MustChangePassword, Application.Employees.PhotoVersion.Of(PhotoUpdatedAtUtc));
    }

    private IQueryable<Row> Rows() =>
        from e in db.Employees.AsNoTracking()
        join d in db.Departments on e.DepartmentId equals d.Id
        join u in db.Users on e.UserId equals u.Id
        join ur in db.UserRoles on u.Id equals ur.UserId
        join r in db.Roles on ur.RoleId equals r.Id
        select new Row
        {
            Employee = e, Department = d.Name, Role = r.Name!, MustChangePassword = u.MustChangePassword, LockoutEnd = u.LockoutEnd,
            PhotoUpdatedAtUtc = db.EmployeePhotos.Where(p => p.EmployeeId == e.Id).Select(p => (DateTime?)p.UpdatedAtUtc).FirstOrDefault()
        };

    private async Task<(Employee Employee, ApplicationUser User, string Role)> LoadAsync(int id, CancellationToken ct)
    {
        var employee = await db.Employees.SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw NotFound();
        var user = await users.FindByIdAsync(employee.UserId) ?? throw NotFound();
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Roles.Employee;
        return (employee, user, role);
    }

    /// <summary>HR runs day-to-day operations for employees; HR and Admin accounts are managed by an Admin, so an HR user can never take over a more privileged login.</summary>
    private void EnsureCanManage(string targetRole)
    {
        if (!caller.IsInRole(Roles.Admin) && targetRole != Roles.Employee)
            throw new ForbiddenException("Only an Admin can manage HR or Admin accounts.");
    }

    private async Task EnsureEmailFreeAsync(string email, int? exceptEmployeeId, CancellationToken ct)
    {
        var taken = await db.Employees.AnyAsync(e => e.Email.ToLower() == email && e.Id != exceptEmployeeId, ct);
        if (taken)
            throw new ValidationAppException("email", "An employee with this email already exists.");
    }

    private async Task<Department> RequireDepartmentAsync(int departmentId, int? currentDepartmentId, CancellationToken ct)
    {
        var department = await db.Departments.SingleOrDefaultAsync(d => d.Id == departmentId, ct)
            ?? throw new ValidationAppException("departmentId", "Choose a valid department.");
        if (!department.IsActive && departmentId != currentDepartmentId)
            throw new ValidationAppException("departmentId", "This department is no longer active.");
        return department;
    }

    private async Task<string> NextCodeAsync(CancellationToken ct)
    {
        // Codes are EMP + zero-padded number, so longest-then-largest is the latest one.
        var last = await db.Employees.OrderByDescending(e => e.EmployeeCode.Length).ThenByDescending(e => e.EmployeeCode)
            .Select(e => e.EmployeeCode).FirstOrDefaultAsync(ct);
        var number = last is not null && int.TryParse(last.AsSpan(3), out var n) ? n : 0;
        return $"EMP{number + 1:D4}";
    }

    private static Employee Build(SaveEmployeeRequest r, string userId, string email, string code) => new()
    {
        UserId = userId,
        EmployeeCode = code,
        FirstName = EmployeeText.Squash(r.FirstName),
        LastName = EmployeeText.Squash(r.LastName),
        Email = email,
        Mobile = EmployeeText.NormalizeMobile(r.Mobile),
        DepartmentId = r.DepartmentId,
        Designation = EmployeeText.Squash(r.Designation),
        DateOfJoining = r.DateOfJoining,
        DateOfBirth = r.DateOfBirth,
        IsActive = true
    };

    private async Task RevokeSessionsAsync(string userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var active = await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var token in active)
            token.RevokedAtUtc = now;
        await db.SaveChangesAsync(ct);
    }

    private static NotFoundException NotFound() => new("Employee not found.");
}

public class DepartmentService(PmsDbContext db) : IDepartmentService
{
    public async Task<IReadOnlyList<DepartmentDto>> ListAsync(CancellationToken ct = default) =>
        await db.Departments.AsNoTracking().Where(d => d.IsActive).OrderBy(d => d.Name)
            .Select(d => new DepartmentDto(d.Id, d.Name)).ToListAsync(ct);
}
