namespace Pms.Application.Employees;

public record EmployeePhotoDto(byte[] Content, string ContentType, long Version);

public record PhotoVersionDto(long? PhotoVersion);

public interface IEmployeePhotoService
{
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>Any signed-in person may view a colleague's photo. Null when the employee has none.</summary>
    Task<EmployeePhotoDto?> GetAsync(int employeeId, CancellationToken ct = default);

    /// <summary>Own photo, or HR/Admin for an employee (Admin only for HR/Admin accounts). The type is detected from the bytes, not the upload's label.</summary>
    Task<PhotoVersionDto> SetAsync(int employeeId, byte[] content, CancellationToken ct = default);

    Task RemoveAsync(int employeeId, CancellationToken ct = default);
}

public static class PhotoVersion
{
    public static long? Of(DateTime? updatedAtUtc) =>
        updatedAtUtc is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)).ToUnixTimeMilliseconds() : null;
}
