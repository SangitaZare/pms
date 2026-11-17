using Pms.Domain.Common;

namespace Pms.Domain.Entities;

/// <summary>One profile picture per employee, kept in its own table so list queries never load image bytes.</summary>
public class EmployeePhoto : BaseEntity
{
    public int EmployeeId { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
}
