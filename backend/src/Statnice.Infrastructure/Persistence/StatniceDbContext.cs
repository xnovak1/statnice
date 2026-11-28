using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Statnice.Infrastructure.Persistence;

/// <summary>
/// The app's database. It holds the ASP.NET Identity user tables (no roles: there is one admin, F7).
/// </summary>
public sealed class StatniceDbContext(DbContextOptions<StatniceDbContext> options)
    : IdentityUserContext<IdentityUser>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // pgvector stores the chunk embeddings (ADR-0002).
        builder.HasPostgresExtension("vector");
    }
}
