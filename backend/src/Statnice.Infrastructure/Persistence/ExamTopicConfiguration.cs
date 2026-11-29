using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Statnice.Domain.Topics;

namespace Statnice.Infrastructure.Persistence;

internal sealed class ExamTopicConfiguration : IEntityTypeConfiguration<ExamTopic>
{
    public void Configure(EntityTypeBuilder<ExamTopic> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).IsRequired().HasMaxLength(ExamTopic.MaxNameLength);
        // A backstop for the use cases, which also reject names that differ only in case.
        builder.HasIndex(t => t.Name).IsUnique();
    }
}
