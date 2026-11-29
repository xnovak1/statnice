using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Statnice.Domain.Documents;
using Statnice.Domain.Topics;

namespace Statnice.Infrastructure.Persistence;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Name).IsRequired();
        builder.Property(d => d.OriginalFormat).HasConversion<string>();
        builder.Property(d => d.Format).HasConversion<string>();
        builder.Property(d => d.Status).HasConversion<string>();
        builder.Property(d => d.Failure).HasConversion<string>();
        builder.ComplexProperty(d => d.ProcessedWith);
        builder.HasIndex(d => d.UploadedAt);

        // Many-to-many to the exam topics (F6); deleting either side removes only the links.
        builder.HasMany(d => d.Topics)
            .WithMany()
            .UsingEntity(
                "DocumentTopics",
                topic => topic.HasOne(typeof(ExamTopic)).WithMany().HasForeignKey("TopicId").OnDelete(DeleteBehavior.Cascade),
                document => document.HasOne(typeof(Document)).WithMany().HasForeignKey("DocumentId").OnDelete(DeleteBehavior.Cascade),
                link =>
                {
                    link.HasKey("DocumentId", "TopicId");
                    link.HasIndex("TopicId");
                });
    }
}
