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

public class EmployeePhotoServiceTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly byte[] Webp = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 1, 2, 3, 4, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly PmsDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly FakeCaller _caller = new();
    private readonly EmployeePhotoService _service;
    private int _admin, _hr, _rahul, _meera;

    public EmployeePhotoServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PmsDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddPmsIdentity();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<PmsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        _service = new EmployeePhotoService(_db, _users, _caller);
        Seed().GetAwaiter().GetResult();
    }

    private async Task Seed()
    {
        var roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Admin, Roles.HR, Roles.Employee })
            await roles.CreateAsync(new IdentityRole(role));
        var dept = new Department { Name = "Engineering" };
        _db.Departments.Add(dept);
        await _db.SaveChangesAsync();

        async Task<int> Person(string email, string role, string code)
        {
            var user = new ApplicationUser { UserName = email, Email = email };
            Assert.True((await _users.CreateAsync(user, "Start@1234")).Succeeded);
            await _users.AddToRoleAsync(user, role);
            var e = new Employee
            {
                UserId = user.Id, EmployeeCode = code, FirstName = "A", LastName = code, Email = email, Mobile = "9876543210",
                DepartmentId = dept.Id, Designation = "x", DateOfJoining = new DateOnly(2023, 1, 1), DateOfBirth = new DateOnly(1990, 1, 1)
            };
            _db.Employees.Add(e);
            await _db.SaveChangesAsync();
            return e.Id;
        }

        _admin = await Person("admin@company.com", Roles.Admin, "EMP0001");
        _hr = await Person("priya@company.com", Roles.HR, "EMP0002");
        _rahul = await Person("rahul@company.com", Roles.Employee, "EMP0003");
        _meera = await Person("meera@company.com", Roles.Employee, "EMP0004");
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public async Task An_employee_can_set_their_own_picture_and_it_is_returned()
    {
        _caller.Become(Roles.Employee, _rahul);
        var result = await _service.SetAsync(_rahul, Jpeg);

        Assert.NotNull(result.PhotoVersion);
        var photo = await _service.GetAsync(_rahul);
        Assert.Equal("image/jpeg", photo!.ContentType);
        Assert.Equal(Jpeg, photo.Content);
        Assert.Equal(result.PhotoVersion, photo.Version);
    }

    [Fact]
    public async Task Png_and_webp_are_accepted_with_their_own_types()
    {
        _caller.Become(Roles.Employee, _rahul);
        await _service.SetAsync(_rahul, Png);
        Assert.Equal("image/png", (await _service.GetAsync(_rahul))!.ContentType);
        await _service.SetAsync(_rahul, Webp);
        Assert.Equal("image/webp", (await _service.GetAsync(_rahul))!.ContentType);
    }

    [Fact]
    public async Task Replacing_keeps_one_row_and_changes_the_version()
    {
        _caller.Become(Roles.Employee, _rahul);
        var first = await _service.SetAsync(_rahul, Jpeg);
        await Task.Delay(15);
        var second = await _service.SetAsync(_rahul, Png);

        Assert.Equal(1, await _db.EmployeePhotos.CountAsync());
        Assert.NotEqual(first.PhotoVersion, second.PhotoVersion);
    }

    [Theory]
    [InlineData("svg")]
    [InlineData("gif")]
    [InlineData("text")]
    [InlineData("tiny")]
    public async Task Anything_that_is_not_a_real_jpg_png_or_webp_is_refused(string kind)
    {
        _caller.Become(Roles.Employee, _rahul);
        var bytes = kind switch
        {
            "svg" => "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray(),
            "gif" => "GIF89a....."u8.ToArray(),
            "text" => "this is not a picture"u8.ToArray(),
            _ => new byte[] { 0xFF, 0xD8 } // too short to be a JPEG
        };
        var ex = await Assert.ThrowsAsync<ValidationAppException>(() => _service.SetAsync(_rahul, bytes));
        Assert.Contains("photo", ex.Errors.Keys);
        Assert.Empty(await _db.EmployeePhotos.ToListAsync());
    }

    [Fact]
    public async Task An_empty_or_oversized_file_is_refused()
    {
        _caller.Become(Roles.Employee, _rahul);
        await Assert.ThrowsAsync<ValidationAppException>(() => _service.SetAsync(_rahul, []));

        var big = new byte[IEmployeePhotoService.MaxBytes + 1];
        Jpeg.CopyTo(big, 0);
        await Assert.ThrowsAsync<ValidationAppException>(() => _service.SetAsync(_rahul, big));

        var exactly = new byte[IEmployeePhotoService.MaxBytes];
        Jpeg.CopyTo(exactly, 0);
        await _service.SetAsync(_rahul, exactly); // the limit itself is allowed
    }

    [Fact]
    public async Task An_employee_cannot_change_a_colleagues_picture()
    {
        _caller.Become(Roles.Employee, _rahul);
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.SetAsync(_meera, Jpeg));
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.RemoveAsync(_meera));
    }

    [Fact]
    public async Task HR_can_change_an_employees_picture_but_not_an_HR_or_Admin_one()
    {
        _caller.Become(Roles.HR, _hr);
        await _service.SetAsync(_meera, Jpeg);
        await _service.SetAsync(_hr, Jpeg); // their own is always allowed
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.SetAsync(_admin, Jpeg));
    }

    [Fact]
    public async Task An_Admin_can_change_anyones_picture()
    {
        _caller.Become(Roles.Admin, _admin);
        await _service.SetAsync(_hr, Jpeg);
        await _service.SetAsync(_rahul, Jpeg);
        Assert.Equal(2, await _db.EmployeePhotos.CountAsync());
    }

    [Fact]
    public async Task Remove_deletes_the_picture_and_is_safe_to_repeat()
    {
        _caller.Become(Roles.Employee, _rahul);
        await _service.SetAsync(_rahul, Jpeg);
        await _service.RemoveAsync(_rahul);
        Assert.Null(await _service.GetAsync(_rahul));
        await _service.RemoveAsync(_rahul); // no error the second time
    }

    [Fact]
    public async Task Anyone_can_look_up_a_picture_and_an_employee_without_one_gives_null()
    {
        _caller.Become(Roles.Employee, _rahul);
        await _service.SetAsync(_rahul, Jpeg);
        _caller.Become(Roles.Employee, _meera);
        Assert.NotNull(await _service.GetAsync(_rahul));
        Assert.Null(await _service.GetAsync(_meera));
    }

    [Fact]
    public async Task An_unknown_employee_is_not_found()
    {
        _caller.Become(Roles.Admin, _admin);
        await Assert.ThrowsAsync<NotFoundException>(() => _service.SetAsync(9999, Jpeg));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.RemoveAsync(9999));
    }

    [Fact]
    public async Task The_employee_list_and_detail_carry_the_picture_version()
    {
        _caller.Become(Roles.Employee, _rahul);
        var set = await _service.SetAsync(_rahul, Jpeg);

        var employees = new EmployeeService(_db, _users, _caller, TimeProvider.System, NullLogger<EmployeeService>.Instance);
        Assert.Equal(set.PhotoVersion, (await employees.GetAsync(_rahul)).PhotoVersion);
        Assert.Null((await employees.GetAsync(_meera)).PhotoVersion);

        var list = await employees.ListAsync(new EmployeeListQuery(PageSize: 50));
        Assert.Equal(set.PhotoVersion, list.Items.Single(e => e.Id == _rahul).PhotoVersion);
        Assert.Equal(4, list.Total); // the photo join does not duplicate people
    }

    private sealed class FakeCaller : ICurrentUser
    {
        public string Role { get; private set; } = Roles.Admin;
        public int EmployeeId { get; private set; }
        public bool IsAuthenticated => true;
        public string UserId => "caller";
        public bool IsInRole(string role) => Role == role;
        public void Become(string role, int employeeId) => (Role, EmployeeId) = (role, employeeId);
    }
}
