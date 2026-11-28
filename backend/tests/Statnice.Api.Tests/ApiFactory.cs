using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Statnice.Infrastructure.Persistence;

namespace Statnice.Api.Tests;

/// <summary>Runs the real API in memory with the given database connection string.</summary>
public sealed class ApiFactory(string? connectionString) : WebApplicationFactory<Program>
{
    public ApiFactory(PostgresFixture postgres)
        : this(postgres.ConnectionString)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{DatabaseOptions.ConnectionStringName}", connectionString);
    }
}
