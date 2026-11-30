using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Statnice.Domain.Documents;

namespace Statnice.Infrastructure.Persistence;

/// <summary>The persistent processing queue (L3): one row per processing job, removed once it is done.</summary>
internal sealed class ProcessingJobConfiguration : IEntityTypeConfiguration<ProcessingJob>
{
    public void Configure(EntityTypeBuilder<ProcessingJob> builder)
    {
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(j => j.LastFailure).HasConversion<string>().HasMaxLength(64);

        // Deleting a document removes its jobs; a job already running finds no document and does nothing.
        builder.HasOne<Document>().WithMany().HasForeignKey(j => j.DocumentId).OnDelete(DeleteBehavior.Cascade);

        // Workers claim the job that has been available the longest.
        builder.HasIndex(j => j.AvailableAt);
    }
}
