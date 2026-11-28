using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Statnice.Infrastructure.Persistence;

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without running the API or a database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<StatniceDbContext>
{
    public StatniceDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<StatniceDbContext>();
        builder.UseStatnicePostgres("Host=localhost;Database=statnice");
        return new StatniceDbContext(builder.Options);
    }
}
