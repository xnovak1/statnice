using Microsoft.EntityFrameworkCore;

namespace Statnice.Infrastructure.Persistence;

public sealed class StatniceDbContext(DbContextOptions<StatniceDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // pgvector stores the chunk embeddings (ADR-0002).
        modelBuilder.HasPostgresExtension("vector");
    }
}
