using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Domain.Rules;
using Pms.Infrastructure.Identity;

namespace Pms.Infrastructure.Persistence;

/// <summary>First-run data: roles, one Admin account, departments, the four leave types and default settings. Safe to run repeatedly.</summary>
public static class DbSeeder
{
    private static readonly string[] DepartmentNames = ["Engineering", "Sales", "Finance", "Human Resources"];

    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var db = services.GetRequiredService<PmsDbContext>();
        var config = services.GetRequiredService<IConfiguration>();

        await SeedRolesAsync(services.GetRequiredService<RoleManager<IdentityRole>>());
        await SeedDepartmentsAsync(db, ct);
        await SeedLeaveTypesAsync(db, ct);
        await SeedSettingsAsync(db, ct);
        await SeedAdminAsync(db, services.GetRequiredService<UserManager<ApplicationUser>>(), config, ct);
    }

    private static async Task SeedRolesAsync(RoleManager<IdentityRole> roles)
    {
        foreach (var name in new[] { Roles.Admin, Roles.HR, Roles.Employee })
            if (!await roles.RoleExistsAsync(name))
                await roles.CreateAsync(new IdentityRole(name));
    }

    private static async Task SeedDepartmentsAsync(PmsDbContext db, CancellationToken ct)
    {
        var existing = await db.Departments.Select(d => d.Name).ToListAsync(ct);
        foreach (var name in DepartmentNames.Except(existing))
            db.Departments.Add(new Department { Name = name });
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedLeaveTypesAsync(PmsDbContext db, CancellationToken ct)
    {
        LeaveType[] types =
        [
            new() { Name = "Casual Leave", Code = "CL", AnnualQuota = 12, IsPaid = true,  AllowHalfDay = true,  MaxBackDays = 0 },
            new() { Name = "Sick Leave",   Code = "SL", AnnualQuota = 6,  IsPaid = true,  AllowHalfDay = true,  MaxBackDays = 7 },
            new() { Name = "Earned Leave", Code = "EL", AnnualQuota = 12, IsPaid = true,  AllowHalfDay = false, MaxBackDays = 0 },
            new() { Name = "Unpaid Leave", Code = "UL", AnnualQuota = null, IsPaid = false, AllowHalfDay = true, MaxBackDays = 0 }
        ];

        var existing = await db.LeaveTypes.Select(t => t.Code).ToListAsync(ct);
        db.LeaveTypes.AddRange(types.Where(t => !existing.Contains(t.Code)));
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedSettingsAsync(PmsDbContext db, CancellationToken ct)
    {
        var existing = await db.SystemSettings.Select(s => s.Key).ToListAsync(ct);
        foreach (var (key, value) in SettingKeys.Defaults.Where(d => !existing.Contains(d.Key)))
            db.SystemSettings.Add(new SystemSetting { Key = key, Value = value, UpdatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedAdminAsync(PmsDbContext db, UserManager<ApplicationUser> users, IConfiguration config, CancellationToken ct)
    {
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return; // nothing configured: never invent a default password

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, MustChangePassword = true };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
                throw new InvalidOperationException("Could not seed the Admin account: " + string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, Roles.Admin);
        }

        // Admin also needs an Employee profile: approvals, corrections and notifications reference employees.
        if (!await db.Employees.AnyAsync(e => e.UserId == user.Id, ct))
        {
            var hr = await db.Departments.FirstAsync(d => d.Name == "Human Resources", ct);
            db.Employees.Add(new Employee
            {
                UserId = user.Id,
                EmployeeCode = "EMP0001",
                FirstName = "System",
                LastName = "Admin",
                Email = email,
                Mobile = "9000000000",
                DepartmentId = hr.Id,
                Designation = "Administrator",
                DateOfJoining = new DateOnly(2026, 1, 1),
                DateOfBirth = new DateOnly(1990, 1, 1)
            });
            await db.SaveChangesAsync(ct);
        }
    }
}
