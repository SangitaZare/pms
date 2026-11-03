using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Infrastructure;
using Pms.Infrastructure.Identity;
using Pms.Infrastructure.Persistence;

namespace Pms.Tests.Employees;

public class EmployeeServiceTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly PmsDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly FakeCaller _caller = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 11, 3, 4, 0, 0, TimeSpan.Zero));
    private readonly EmployeeService _service;
    private int _engineering, _sales, _retired;
    private EmployeeDto _admin = null!, _hr = null!, _worker = null!;

    public EmployeeServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PmsDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddPmsIdentity();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<PmsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        _service = new EmployeeService(_db, _users, _caller, _clock, NullLogger<EmployeeService>.Instance);
        Seed().GetAwaiter().GetResult();
    }

    private async Task Seed()
    {
        var roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Admin, Roles.HR, Roles.Employee })
            await roles.CreateAsync(new IdentityRole(role));

        var eng = new Department { Name = "Engineering" };
        var sales = new Department { Name = "Sales" };
        var retired = new Department { Name = "Retired", IsActive = false };
        _db.Departments.AddRange(eng, sales, retired);
        await _db.SaveChangesAsync();
        (_engineering, _sales, _retired) = (eng.Id, sales.Id, retired.Id);

        _admin = await SeedPerson("admin@company.com", "System", "Admin", Roles.Admin, "EMP0001");
        _hr = await SeedPerson("priya.shah@company.com", "Priya", "Shah", Roles.HR, "EMP0002");
        _worker = await SeedPerson("rahul.patil@company.com", "Rahul", "Patil", Roles.Employee, "EMP0014");
        _caller.Become(Roles.Admin, _admin.Id);
    }

    private async Task<EmployeeDto> SeedPerson(string email, string first, string last, string role, string code)
    {
        var user = new ApplicationUser { UserName = email, Email = email, MustChangePassword = false };
        Assert.True((await _users.CreateAsync(user, "Start@1234")).Succeeded);
        await _users.AddToRoleAsync(user, role);
        var employee = new Employee
        {
            UserId = user.Id, EmployeeCode = code, FirstName = first, LastName = last, Email = email, Mobile = "9876543210",
            DepartmentId = _engineering, Designation = "Engineer", DateOfJoining = new DateOnly(2023, 6, 12),
            DateOfBirth = new DateOnly(1995, 1, 1)
        };
        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();
        return await _service.GetAsync(employee.Id);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private SaveEmployeeRequest Request(string email = "aisha.khan@company.com", string role = Roles.Employee, int? department = null) => new(
        "Aisha", "Khan", email, "98765 43210", department ?? _engineering, "Product Designer",
        new DateOnly(2026, 11, 3), new DateOnly(1999, 3, 15), role);

    private async Task<string> LoginAs(ApplicationUser user, string password) =>
        await _users.CheckPasswordAsync(user, password) ? "ok" : "bad";

    // ---------- create ----------

    [Fact]
    public async Task Create_makes_login_and_profile_with_the_next_code_and_a_temporary_password()
    {
        var result = await _service.CreateAsync(Request());

        Assert.Equal("EMP0015", result.Employee.EmployeeCode); // after the highest existing code
        Assert.Equal(Roles.Employee, result.Employee.Role);
        Assert.True(result.Employee.MustChangePassword);
        Assert.True(result.Employee.IsActive);
        Assert.Equal("9876543210", result.Employee.Mobile); // spaces removed
        var user = await _users.FindByEmailAsync("aisha.khan@company.com");
        Assert.Equal("ok", await LoginAs(user!, result.TemporaryPassword));
    }

    [Fact]
    public async Task Create_numbers_codes_one_after_another()
    {
        var first = await _service.CreateAsync(Request("one@company.com"));
        var second = await _service.CreateAsync(Request("two@company.com"));
        Assert.Equal("EMP0015", first.Employee.EmployeeCode);
        Assert.Equal("EMP0016", second.Employee.EmployeeCode);
    }

    [Theory]
    [InlineData("aisha.khan@company.com")]
    [InlineData("AISHA.KHAN@COMPANY.COM")]
    [InlineData("  Aisha.Khan@Company.com ")]
    public async Task Create_rejects_a_duplicate_email_in_any_case(string second)
    {
        await _service.CreateAsync(Request("aisha.khan@company.com"));
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => _service.CreateAsync(Request(second)));
        Assert.Contains("email", ex.Errors.Keys);
        Assert.Equal(1, await _db.Employees.CountAsync(e => e.FirstName == "Aisha"));
    }

    [Fact]
    public async Task Create_tidies_names_and_designation()
    {
        var messy = Request() with { FirstName = "  Mary   Ann ", LastName = "O'Brien", Designation = "  Senior   Designer " };
        var result = await _service.CreateAsync(messy);
        Assert.Equal("Mary Ann", result.Employee.FirstName);
        Assert.Equal("Senior Designer", result.Employee.Designation);
    }

    [Fact]
    public async Task Only_an_Admin_can_create_HR()
    {
        _caller.Become(Roles.HR, _hr.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.CreateAsync(Request(role: Roles.HR)));
        Assert.Empty(await _db.Employees.Where(e => e.Email == "aisha.khan@company.com").ToListAsync());

        _caller.Become(Roles.Admin, _admin.Id);
        var created = await _service.CreateAsync(Request(role: Roles.HR));
        Assert.Equal(Roles.HR, created.Employee.Role);
    }

    [Fact]
    public async Task HR_can_create_an_employee()
    {
        _caller.Become(Roles.HR, _hr.Id);
        var created = await _service.CreateAsync(Request());
        Assert.Equal(Roles.Employee, created.Employee.Role);
    }

    [Fact]
    public async Task Admin_accounts_cannot_be_created_through_the_api()
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => _service.CreateAsync(Request(role: Roles.Admin)));
        Assert.Contains("role", ex.Errors.Keys);
    }

    [Fact]
    public async Task Create_rejects_unknown_and_inactive_departments()
    {
        var unknown = await Assert.ThrowsAsync<ValidationAppException>(() => _service.CreateAsync(Request(department: 9999)));
        Assert.Contains("departmentId", unknown.Errors.Keys);
        var inactive = await Assert.ThrowsAsync<ValidationAppException>(() => _service.CreateAsync(Request(department: _retired)));
        Assert.Contains("departmentId", inactive.Errors.Keys);
    }

    // ---------- list / get ----------

    [Fact]
    public async Task List_pages_and_orders_by_name()
    {
        var page1 = await _service.ListAsync(new EmployeeListQuery(PageSize: 2));
        Assert.Equal(3, page1.Total);
        Assert.Equal(["Priya", "Rahul"], page1.Items.Select(i => i.FirstName).ToArray());

        var page2 = await _service.ListAsync(new EmployeeListQuery(Page: 2, PageSize: 2));
        Assert.Single(page2.Items);
        Assert.Equal("System", page2.Items[0].FirstName);
    }

    [Theory]
    [InlineData("rahul", 1)]
    [InlineData("PATIL", 1)]
    [InlineData("rahul patil", 1)]
    [InlineData("EMP0002", 1)]
    [InlineData("@company.com", 3)]
    [InlineData("nobody", 0)]
    public async Task List_searches_name_code_and_email(string term, int expected)
    {
        var result = await _service.ListAsync(new EmployeeListQuery(Search: term));
        Assert.Equal(expected, result.Total);
    }

    [Fact]
    public async Task List_filters_by_department_and_status()
    {
        await _service.UpdateAsync(_worker.Id, Request("rahul.patil@company.com", department: _sales) with { FirstName = "Rahul", LastName = "Patil" });
        await _service.SetStatusAsync(_worker.Id, false);

        Assert.Equal(1, (await _service.ListAsync(new EmployeeListQuery(DepartmentId: _sales))).Total);
        Assert.Equal(1, (await _service.ListAsync(new EmployeeListQuery(Status: EmployeeStatusFilter.Inactive))).Total);
        Assert.Equal(2, (await _service.ListAsync(new EmployeeListQuery(Status: EmployeeStatusFilter.Active))).Total);
    }

    [Fact]
    public async Task Get_unknown_employee_is_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(9999));

    // ---------- update ----------

    [Fact]
    public async Task Update_changes_profile_and_the_login_email_together()
    {
        var updated = await _service.UpdateAsync(_worker.Id, Request("rahul.new@company.com") with { FirstName = "Rahul", LastName = "Patil" });

        Assert.Equal("rahul.new@company.com", updated.Email);
        Assert.NotNull(await _users.FindByEmailAsync("rahul.new@company.com"));
        Assert.Null(await _users.FindByEmailAsync("rahul.patil@company.com"));
    }

    [Fact]
    public async Task Update_can_keep_the_same_email()
    {
        var updated = await _service.UpdateAsync(_worker.Id, Request("rahul.patil@company.com") with { Designation = "Lead" });
        Assert.Equal("Lead", updated.Designation);
    }

    [Fact]
    public async Task Update_rejects_another_employees_email()
    {
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() =>
            _service.UpdateAsync(_worker.Id, Request("priya.shah@company.com")));
        Assert.Contains("email", ex.Errors.Keys);
    }

    [Fact]
    public async Task Update_lets_an_employee_stay_in_a_department_that_was_retired_later()
    {
        var person = (await _service.CreateAsync(Request("temp@company.com"))).Employee;
        var dept = await _db.Departments.FindAsync(_engineering);
        dept!.IsActive = false;
        await _db.SaveChangesAsync();

        var updated = await _service.UpdateAsync(person.Id, Request("temp@company.com", department: _engineering));
        Assert.Equal(_engineering, updated.DepartmentId);
        await Assert.ThrowsAsync<ValidationAppException>(() => _service.UpdateAsync(person.Id, Request("temp@company.com", department: _retired)));
    }

    [Fact]
    public async Task HR_cannot_edit_another_HR_or_the_Admin()
    {
        _caller.Become(Roles.HR, _hr.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.UpdateAsync(_hr.Id, Request("priya.shah@company.com", Roles.HR)));
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.UpdateAsync(_admin.Id, Request("admin@company.com", Roles.Admin)));
    }

    [Fact]
    public async Task HR_cannot_change_a_role()
    {
        _caller.Become(Roles.HR, _hr.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.UpdateAsync(_worker.Id, Request("rahul.patil@company.com", Roles.HR)));
    }

    [Fact]
    public async Task Admin_can_promote_an_employee_and_their_sessions_end()
    {
        var token = new RefreshToken { UserId = (await _users.FindByEmailAsync("rahul.patil@company.com"))!.Id, TokenHash = "h", ExpiresAtUtc = DateTime.UtcNow.AddDays(1) };
        _db.RefreshTokens.Add(token);
        await _db.SaveChangesAsync();

        var updated = await _service.UpdateAsync(_worker.Id, Request("rahul.patil@company.com", Roles.HR));

        Assert.Equal(Roles.HR, updated.Role);
        Assert.NotNull((await _db.RefreshTokens.SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task The_Admin_role_cannot_be_given_taken_away_or_self_changed()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => _service.UpdateAsync(_admin.Id, Request("admin@company.com", Roles.Employee)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _service.UpdateAsync(_worker.Id, Request("rahul.patil@company.com", Roles.Admin)));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
        {
            _caller.Become(Roles.Admin, _hr.Id); // an Admin acting on their own HR-role profile
            return _service.UpdateAsync(_hr.Id, Request("priya.shah@company.com", Roles.Employee));
        });
    }

    // ---------- status ----------

    [Fact]
    public async Task Deactivating_ends_sessions_and_reactivating_restores_the_account()
    {
        var userId = (await _users.FindByEmailAsync("rahul.patil@company.com"))!.Id;
        _db.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = "h", ExpiresAtUtc = DateTime.UtcNow.AddDays(1) });
        await _db.SaveChangesAsync();

        var off = await _service.SetStatusAsync(_worker.Id, false);
        Assert.False(off.IsActive);
        Assert.NotNull((await _db.RefreshTokens.SingleAsync()).RevokedAtUtc);

        Assert.True((await _service.SetStatusAsync(_worker.Id, true)).IsActive);
        Assert.True((await _service.SetStatusAsync(_worker.Id, true)).IsActive); // idempotent
    }

    [Fact]
    public async Task Nobody_can_deactivate_themselves()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => _service.SetStatusAsync(_admin.Id, false));
    }

    [Fact]
    public async Task HR_cannot_deactivate_HR_or_Admin()
    {
        _caller.Become(Roles.HR, _hr.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.SetStatusAsync(_admin.Id, false));
        _caller.Become(Roles.HR, 12345); // a second HR person
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.SetStatusAsync(_hr.Id, false));
    }

    // ---------- reset password / unlock ----------

    [Fact]
    public async Task Reset_password_replaces_it_forces_a_change_clears_lockout_and_ends_sessions()
    {
        var user = (await _users.FindByEmailAsync("rahul.patil@company.com"))!;
        user.MustChangePassword = false;
        await _users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10));
        _db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = "h", ExpiresAtUtc = DateTime.UtcNow.AddDays(1) });
        await _db.SaveChangesAsync();

        var reset = await _service.ResetPasswordAsync(_worker.Id);

        user = (await _users.FindByEmailAsync("rahul.patil@company.com"))!;
        Assert.Equal("ok", await LoginAs(user, reset.TemporaryPassword));
        Assert.Equal("bad", await LoginAs(user, "Start@1234"));
        Assert.True(user.MustChangePassword);
        Assert.False(await _users.IsLockedOutAsync(user));
        Assert.NotNull((await _db.RefreshTokens.SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task Reset_password_gives_a_different_password_each_time()
    {
        var a = await _service.ResetPasswordAsync(_worker.Id);
        var b = await _service.ResetPasswordAsync(_worker.Id);
        Assert.NotEqual(a.TemporaryPassword, b.TemporaryPassword);
    }

    [Fact]
    public async Task Reset_password_is_blocked_for_yourself_and_for_higher_roles()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => _service.ResetPasswordAsync(_admin.Id));

        _caller.Become(Roles.HR, _hr.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.ResetPasswordAsync(_admin.Id)); // would let HR take over the Admin login
    }

    [Fact]
    public async Task Unlock_clears_the_lockout()
    {
        var user = (await _users.FindByEmailAsync("rahul.patil@company.com"))!;
        await _users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10));
        Assert.True((await _service.GetAsync(_worker.Id)).IsLocked);

        var unlocked = await _service.UnlockAsync(_worker.Id);
        Assert.False(unlocked.IsLocked);
    }

    // ---------- helpers ----------

    private sealed class FakeCaller : ICurrentUser
    {
        public string Role { get; private set; } = Roles.Admin;
        public int EmployeeId { get; private set; }
        public bool IsAuthenticated => true;
        public string UserId => "caller";
        public bool IsInRole(string role) => Role == role;
        public void Become(string role, int employeeId) => (Role, EmployeeId) = (role, employeeId);
    }

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
