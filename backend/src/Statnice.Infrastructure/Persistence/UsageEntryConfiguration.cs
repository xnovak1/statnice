using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Statnice.Domain.Usage;

namespace Statnice.Infrastructure.Persistence;

/// <summary>The usage ledger (F9): a cost, a kind and a time per AI call, and nothing else.</summary>
internal sealed class UsageEntryConfiguration : IEntityTypeConfiguration<UsageEntry>
{
    public void Configure(EntityTypeBuilder<UsageEntry> builder)
    {
        builder.Property<long>("Id").UseIdentityAlwaysColumn();
        builder.HasKey("Id");
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(32);
        // OpenRouter reports costs of a fraction of a cent, e.g. 0.00000016 for a short embedding.
        builder.Property(e => e.Cost).HasPrecision(18, 12);
        // The day's total is summed over a range of times.
        builder.HasIndex(e => e.RecordedAt);
    }
}
