using Microsoft.Extensions.Options;

namespace Statnice.Api.Tests;

public sealed class StartupConfigurationTests
{
    [Fact]
    public void Startup_fails_with_a_clear_error_when_the_connection_string_is_missing()
    {
        using var factory = new ApiFactory(connectionString: null);

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("'ConnectionStrings:statnice' is required", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Startup_fails_with_a_clear_error_when_the_connection_string_is_malformed()
    {
        using var factory = new ApiFactory(connectionString: "this is not a connection string");

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("'ConnectionStrings:statnice' is not a valid PostgreSQL connection string", exception.Message, StringComparison.Ordinal);
    }
}
