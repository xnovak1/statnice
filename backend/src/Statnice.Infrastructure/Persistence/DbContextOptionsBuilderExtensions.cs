using Microsoft.EntityFrameworkCore;

namespace Statnice.Infrastructure.Persistence;

internal static class DbContextOptionsBuilderExtensions
{
    /// <summary>The one place that configures Npgsql with pgvector, shared by runtime and design time.</summary>
    public static DbContextOptionsBuilder UseStatnicePostgres(this DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.UseVector());
}
