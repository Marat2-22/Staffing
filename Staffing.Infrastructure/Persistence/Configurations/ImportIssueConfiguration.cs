using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Staffing.Domain.Entities;

namespace Staffing.Infrastructure.Persistence.Configurations;

public sealed class ImportIssueConfiguration : IEntityTypeConfiguration<ImportIssue>
{
    public void Configure(EntityTypeBuilder<ImportIssue> b)
    {
        b.ToTable("import_issue");

        b.HasKey(x => x.Id);

        b.Property(x => x.SheetName).HasMaxLength(128).IsRequired();
        b.Property(x => x.IssueCode).HasMaxLength(128).IsRequired();
        b.Property(x => x.Message).HasMaxLength(2000).IsRequired();

        b.Property(x => x.HeaderPath).HasMaxLength(1000);
        b.Property(x => x.HeaderPathNormalized).HasMaxLength(1000);
        b.Property(x => x.MetricKey).HasMaxLength(200);
        b.Property(x => x.RawValue).HasMaxLength(1000);

        b.HasIndex(x => x.ImportId);
        b.HasIndex(x => new { x.ImportId, x.Severity });

        b.HasOne(x => x.Import)
            .WithMany()
            .HasForeignKey(x => x.ImportId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
