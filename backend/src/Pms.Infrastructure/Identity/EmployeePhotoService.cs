using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Domain.Entities;
using Pms.Infrastructure.Persistence;

namespace Pms.Infrastructure.Identity;

public class EmployeePhotoService(PmsDbContext db, UserManager<ApplicationUser> users, ICurrentUser caller) : IEmployeePhotoService
{
    public async Task<EmployeePhotoDto?> GetAsync(int employeeId, CancellationToken ct = default)
    {
        var photo = await db.EmployeePhotos.AsNoTracking().SingleOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
        return photo is null ? null : new EmployeePhotoDto(photo.Content, photo.ContentType, PhotoVersion.Of(photo.UpdatedAtUtc)!.Value);
    }

    public async Task<PhotoVersionDto> SetAsync(int employeeId, byte[] content, CancellationToken ct = default)
    {
        await EnsureCanChangeAsync(employeeId, ct);

        if (content.Length == 0)
            throw new ValidationAppException("photo", "Choose a picture to upload.");
        if (content.Length > IEmployeePhotoService.MaxBytes)
            throw new ValidationAppException("photo", "The picture is too large. The limit is 2 MB.");
        var type = Detect(content)
            ?? throw new ValidationAppException("photo", "Use a JPG, PNG or WebP picture.");

        var photo = await db.EmployeePhotos.SingleOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
        if (photo is null)
            db.EmployeePhotos.Add(photo = new EmployeePhoto { EmployeeId = employeeId });
        photo.Content = content;
        photo.ContentType = type;
        await db.SaveChangesAsync(ct); // stamps UpdatedAtUtc, which doubles as the picture's version
        return new PhotoVersionDto(PhotoVersion.Of(photo.UpdatedAtUtc));
    }

    public async Task RemoveAsync(int employeeId, CancellationToken ct = default)
    {
        await EnsureCanChangeAsync(employeeId, ct);
        var photo = await db.EmployeePhotos.SingleOrDefaultAsync(p => p.EmployeeId == employeeId, ct);
        if (photo is null) return; // already gone: removing twice is not an error
        db.EmployeePhotos.Remove(photo);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>People change their own; HR changes employees'; only an Admin changes HR or Admin accounts'.</summary>
    private async Task EnsureCanChangeAsync(int employeeId, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking().SingleOrDefaultAsync(e => e.Id == employeeId, ct)
            ?? throw new NotFoundException("Employee not found.");
        if (caller.EmployeeId == employeeId) return;

        if (!caller.IsInRole(Roles.HR) && !caller.IsInRole(Roles.Admin))
            throw new ForbiddenException("You can only change your own picture.");
        if (caller.IsInRole(Roles.Admin)) return;

        var user = await users.FindByIdAsync(employee.UserId) ?? throw new NotFoundException("Employee not found.");
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Roles.Employee;
        if (role != Roles.Employee)
            throw new ForbiddenException("Only an Admin can change an HR or Admin picture.");
    }

    /// <summary>Looks at the file's first bytes. SVG and everything else are refused on purpose.</summary>
    internal static string? Detect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return "image/png";
        if (b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
        return null;
    }
}
