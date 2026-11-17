using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pms.Application.Common;
using Pms.Application.Employees;

namespace Pms.Api.Controllers;

[ApiController]
[Route("api/employees/{employeeId:int}/photo")]
[Authorize]
public class EmployeePhotosController(IEmployeePhotoService photos) : ControllerBase
{
    /// <summary>The picture itself. 404 when the employee has none.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(int employeeId, CancellationToken ct)
    {
        var photo = await photos.GetAsync(employeeId, ct);
        if (photo is null) return NotFound();

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, max-age=86400"; // the URL carries ?v=<version>, so a new picture is a new URL
        return File(photo.Content, photo.ContentType);
    }

    /// <summary>Upload as multipart form field "file". JPG, PNG or WebP, up to 2 MB.</summary>
    [HttpPut]
    [RequestSizeLimit(IEmployeePhotoService.MaxBytes + 64 * 1024)]
    public async Task<ActionResult<PhotoVersionDto>> Put(int employeeId, IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            throw new ValidationAppException("photo", "Choose a picture to upload.");
        if (file.Length > IEmployeePhotoService.MaxBytes)
            throw new ValidationAppException("photo", "The picture is too large. The limit is 2 MB.");

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        return await photos.SetAsync(employeeId, buffer.ToArray(), ct);
    }

    [HttpDelete]
    public async Task<IActionResult> Delete(int employeeId, CancellationToken ct)
    {
        await photos.RemoveAsync(employeeId, ct);
        return NoContent();
    }
}
