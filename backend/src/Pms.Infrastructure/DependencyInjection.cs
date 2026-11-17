using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pms.Application.Announcements;
using Pms.Application.Attendance;
using Pms.Application.Auth;
using Pms.Application.Calendar;
using Pms.Application.Common;
using Pms.Application.Dashboard;
using Pms.Application.Employees;
using Pms.Application.Leaves;
using Pms.Application.Notifications;
using Pms.Application.Settings;
using Pms.Infrastructure.Announcements;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Calendar;
using Pms.Infrastructure.Identity;
using Pms.Infrastructure.Leaves;
using Pms.Infrastructure.Notifications;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<PmsDbContext>(o =>
            o.UseSqlServer(config.GetConnectionString("Default"), sql => sql.EnableRetryOnFailure()));

        services.AddOptions<JwtOptions>()
            .Bind(config.GetSection(JwtOptions.Section))
            .Validate(o => o.Key.Length >= 32, "Jwt:Key must be at least 32 characters. Set it in user-secrets or an environment variable.")
            .Validate(o => o.AccessTokenMinutes > 0 && o.RefreshTokenDays > 0, "Jwt token lifetimes must be positive.")
            .ValidateOnStart();

        services.AddPmsIdentity();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IEmployeePhotoService, EmployeePhotoService>();
        services.AddScoped<ILeaveService, LeaveService>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<IAnnouncementService, AnnouncementService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IWorkSettingsProvider, WorkSettingsProvider>();
        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<AttendanceService>();
        services.AddScoped<IAttendanceService>(sp => sp.GetRequiredService<AttendanceService>());
        services.AddScoped<IMissedCheckoutProcessor>(sp => sp.GetRequiredService<AttendanceService>());
        services.AddScoped<ICorrectionRequestService>(sp => sp.GetRequiredService<AttendanceService>());
        if (config.GetValue("Jobs:MissedCheckout:Enabled", true))
            services.AddHostedService<MissedCheckoutJob>();

        return services;
    }

    /// <summary>Identity with the spec's password and lockout policy. Public so tests can build the same setup on another store.</summary>
    public static IServiceCollection AddPmsIdentity(this IServiceCollection services)
    {
        services.AddIdentityCore<ApplicationUser>(o =>
            {
                // Password policy from the spec: 8+ characters with upper, lower, digit and special.
                o.Password.RequiredLength = 8;
                o.Password.RequireUppercase = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireDigit = true;
                o.Password.RequireNonAlphanumeric = true;

                // 5 wrong attempts lock the account for 15 minutes; HR can unlock earlier.
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;

                o.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<PmsDbContext>();

        return services;
    }
}
