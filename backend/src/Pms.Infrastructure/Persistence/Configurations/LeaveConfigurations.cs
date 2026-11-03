using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pms.Domain.Entities;

namespace Pms.Infrastructure.Persistence.Configurations;

public class LeaveTypeConfiguration : IEntityTypeConfiguration<LeaveType>
{
    public void Configure(EntityTypeBuilder<LeaveType> b)
    {
        b.Property(x => x.Name).HasMaxLength(50).IsRequired();
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.Property(x => x.AnnualQuota).HasPrecision(5, 1);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    public void Configure(EntityTypeBuilder<LeaveRequest> b)
    {
        b.Property(x => x.TotalDays).HasPrecision(4, 1);
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.ReviewComment).HasMaxLength(500);

        b.Property(x => x.RowVersion).IsRowVersion();

        b.HasIndex(x => x.Status);
        b.HasIndex(x => new { x.EmployeeId, x.FromDate, x.ToDate });

        b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Employee>().WithMany().HasForeignKey(x => x.ReviewedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
