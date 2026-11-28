using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Statnice.Domain.Documents;

namespace Statnice.Infrastructure.Persistence;

/// <summary>
/// The app's database: documents with their chunks, and the ASP.NET Identity user tables
/// (no roles: there is one admin, F7).
/// </summary>
public sealed class StatniceDbContext(DbContextOptions<StatniceDbContext> options)
    : IdentityUserContext<IdentityUser>(options)
{
    public DbSet<Document> Documents => Set<Document>();

    public DbSet<Chunk> Chunks => Set<Chunk>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // pgvector stores the chunk embeddings (ADR-0002).
        builder.HasPostgresExtension("vector");
        builder.ApplyConfigurationsFromAssembly(typeof(StatniceDbContext).Assembly);
    }
}
