using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Statnice.Domain.Documents;
using Statnice.Domain.Topics;
using Statnice.Domain.Usage;

namespace Statnice.Infrastructure.Persistence;

/// <summary>
/// The app's database: documents with their chunks and processing jobs, exam topics, the usage ledger (F9), and the ASP.NET Identity user tables
/// (no roles: there is one admin, F7).
/// </summary>
public sealed class StatniceDbContext(DbContextOptions<StatniceDbContext> options)
    : IdentityUserContext<IdentityUser>(options)
{
    public DbSet<Document> Documents => Set<Document>();

    public DbSet<Chunk> Chunks => Set<Chunk>();

    public DbSet<ExamTopic> ExamTopics => Set<ExamTopic>();

    public DbSet<UsageEntry> UsageEntries => Set<UsageEntry>();

    /// <summary>The persistent processing queue (L3, ADR-0009).</summary>
    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // pgvector stores the chunk embeddings (ADR-0002).
        builder.HasPostgresExtension("vector");
        builder.ApplyConfigurationsFromAssembly(typeof(StatniceDbContext).Assembly);
    }
}
