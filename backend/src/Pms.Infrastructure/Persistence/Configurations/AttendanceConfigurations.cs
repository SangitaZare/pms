using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pms.Domain.Entities;

namespace Pms.Infrastructure.Persistence.Configurations;

public class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> b)
    {
        // One row per employee per day; also serves the EmployeeId + WorkDate lookups.
        b.HasIndex(x => new { x.EmployeeId, x.WorkDate }).IsUnique();
        b.HasIndex(x => x.WorkDate);
        b.Property(x => x.RowVersion).IsRowVersion();

        b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Breaks).WithOne(x => x.AttendanceRecord).HasForeignKey(x => x.AttendanceRecordId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AttendanceBreakConfiguration : IEntityTypeConfiguration<AttendanceBreak>
{
    public void Configure(EntityTypeBuilder<AttendanceBreak> b)
    {
        // At most one running break per day, enforced by the database as well as the service.
        b.HasIndex(x => x.AttendanceRecordId).IsUnique().HasFilter("[EndUtc] IS NULL");
    }
}

public class AttendanceCorrectionConfiguration : IEntityTypeConfiguration<AttendanceCorrection>
{
    public void Configure(EntityTypeBuilder<AttendanceCorrection> b)
    {
        b.Property(x => x.OldValues).IsRequired();
        b.Property(x => x.NewValues).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();

        b.HasOne(x => x.AttendanceRecord).WithMany().HasForeignKey(x => x.AttendanceRecordId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.CorrectedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
