using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pgvector;
using Statnice.Domain.Documents;

namespace Statnice.Infrastructure.Persistence;

internal sealed class ChunkConfiguration : IEntityTypeConfiguration<Chunk>
{
    private static readonly JsonSerializerOptions LocationJson = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<Chunk> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasOne<Document>().WithMany().HasForeignKey(c => c.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.DocumentId, c.Index }).IsUnique();
        builder.Property(c => c.Text).IsRequired();

        builder.Property(c => c.Location)
            .HasColumnType("jsonb")
            .HasConversion(
                location => JsonSerializer.Serialize(location, LocationJson),
                json => JsonSerializer.Deserialize<ChunkLocation>(json, LocationJson)!,
                new ValueComparer<ChunkLocation>(
                    (a, b) => JsonSerializer.Serialize(a, LocationJson) == JsonSerializer.Serialize(b, LocationJson),
                    location => JsonSerializer.Serialize(location, LocationJson).GetHashCode(StringComparison.Ordinal)));

        // A fixed dimension, because the HNSW index needs one (ADR-0002); cosine distance for similarity.
        builder.Property(c => c.Embedding)
            .HasColumnType($"vector({Chunk.EmbeddingDimension})")
            .HasConversion(
                embedding => new Vector(embedding),
                vector => vector.Memory,
                new ValueComparer<ReadOnlyMemory<float>>(
                    (a, b) => a.ToArray().SequenceEqual(b.ToArray()),
                    embedding => embedding.Length));
        builder.HasIndex(c => c.Embedding).HasMethod("hnsw").HasOperators("vector_cosine_ops");
    }
}
