using Microsoft.EntityFrameworkCore;
using Statnice.Application.SystemStatus;

namespace Statnice.Infrastructure.Persistence;

internal sealed class PostgresDatabaseProbe(StatniceDbContext db) : IDatabaseProbe
{
    public async Task<string?> GetPgvectorVersionAsync(CancellationToken cancellationToken) =>
        await db.Database
            .SqlQuery<string>($"SELECT extversion AS \"Value\" FROM pg_extension WHERE extname = 'vector'")
            .SingleOrDefaultAsync(cancellationToken);
}
