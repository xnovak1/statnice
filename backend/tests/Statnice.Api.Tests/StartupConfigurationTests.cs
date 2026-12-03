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
    public void A_startup_failure_is_reported_even_when_the_app_has_shut_down_before_the_test_host_starts()
    {
        // The app fails on its own thread and disposes its services; waiting makes that happen first.
        using var factory = new ApiFactory(connectionString: null) { DelayBeforeStart = TimeSpan.FromSeconds(1) };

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

    [Theory]
    [InlineData(null, ApiFactory.AdminPassword, "Admin:UserName")]
    [InlineData(ApiFactory.AdminUserName, null, "Admin:Password")]
    public void Startup_fails_with_a_clear_error_when_admin_credentials_are_missing(
        string? userName, string? password, string missingKey)
    {
        using var factory = new ApiFactory("Host=localhost;Database=statnice", userName, password);

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains($"'{missingKey}' is required", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Captcha:HmacKey", null, "'Captcha:HmacKey' is required")]
    [InlineData("Captcha:HmacKey", " ", "'Captcha:HmacKey' is required")]
    [InlineData("Captcha:HmacKey", "a-key-of-only-31-characters-xyz", "'Captcha:HmacKey' must be at least 32 characters long")]
    [InlineData("Captcha:MaxNumber", "0", "'Captcha:MaxNumber' must be between 1 and 100000000")]
    [InlineData("Captcha:MaxNumber", "100000001", "'Captcha:MaxNumber' must be between 1 and 100000000")]
    [InlineData("Captcha:ChallengeLifetimeMinutes", "0", "'Captcha:ChallengeLifetimeMinutes' must be a positive number of minutes")]
    public void Startup_fails_with_a_clear_error_when_a_captcha_setting_is_invalid(string key, string? value, string message)
    {
        using var factory = new ApiFactory("Host=localhost;Database=statnice") { Settings = { [key] = value } };

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OpenRouter:ApiKey", null, "'OpenRouter:ApiKey' is required")]
    [InlineData("OpenRouter:EmbeddingModel", null, "'OpenRouter:EmbeddingModel' is required")]
    [InlineData("OpenRouter:EmbeddingModel", " ", "'OpenRouter:EmbeddingModel' is required")]
    [InlineData("OpenRouter:ChatModel", null, "'OpenRouter:ChatModel' is required")]
    [InlineData("OpenRouter:ChatModel", " ", "'OpenRouter:ChatModel' is required")]
    [InlineData("Retrieval:TopK", "0", "'Retrieval:TopK' must be between 1 and 50")]
    [InlineData("Retrieval:TopK", "51", "'Retrieval:TopK' must be between 1 and 50")]
    [InlineData("Quiz:PassagesPerQuestion", "0", "'Quiz:PassagesPerQuestion' must be between 1 and 10")]
    [InlineData("Quiz:PassagesPerQuestion", "11", "'Quiz:PassagesPerQuestion' must be between 1 and 10")]
    [InlineData("CostCap:DailyLimit", "0", "'CostCap:DailyLimit' must be a positive amount of US dollars")]
    [InlineData("CostCap:DailyLimit", "-0.5", "'CostCap:DailyLimit' must be a positive amount of US dollars")]
    [InlineData("Storage:Path", null, "'Storage:Path' is required")]
    [InlineData("Chunking:Length", "0", "'Chunking:Length' must be between 1 and 8000 tokens")]
    [InlineData("Chunking:Length", "8001", "'Chunking:Length' must be between 1 and 8000 tokens")]
    [InlineData("Chunking:Overlap", "-1", "'Chunking:Overlap' must be at least 0 and less than 'Chunking:Length'")]
    [InlineData("Chunking:Overlap", "512", "'Chunking:Overlap' must be at least 0 and less than 'Chunking:Length'")]
    [InlineData("Gotenberg:BaseUrl", null, "'Gotenberg:BaseUrl' is required")]
    [InlineData("Gotenberg:BaseUrl", "gotenberg:3000", "'Gotenberg:BaseUrl' must be an absolute http or https URL")]
    [InlineData("Gotenberg:TimeoutSeconds", "0", "'Gotenberg:TimeoutSeconds' must be a positive number of seconds")]
    [InlineData("Uploads:MaxFileSizeMegabytes", "0", "'Uploads:MaxFileSizeMegabytes' must be a positive number of megabytes")]
    [InlineData("Processing:PollIntervalSeconds", "0", "'Processing:PollIntervalSeconds' must be between 1 and 3600 seconds")]
    [InlineData("Processing:Concurrency", "0", "'Processing:Concurrency' must be between 1 and 16")]
    [InlineData("Processing:Concurrency", "17", "'Processing:Concurrency' must be between 1 and 16")]
    [InlineData("Processing:LeaseMinutes", "0", "'Processing:LeaseMinutes' must be between 1 and 1440 minutes")]
    [InlineData("Processing:LeaseMinutes", "1441", "'Processing:LeaseMinutes' must be between 1 and 1440 minutes")]
    [InlineData("Processing:MaxAttempts", "0", "'Processing:MaxAttempts' must be between 1 and 10")]
    [InlineData("Processing:MaxAttempts", "11", "'Processing:MaxAttempts' must be between 1 and 10")]
    public void Startup_fails_with_a_clear_error_when_a_document_processing_setting_is_invalid(
        string key, string? value, string message)
    {
        using var factory = new ApiFactory("Host=localhost;Database=statnice") { Settings = { [key] = value } };

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("QuestionRateLimit:PermitLimit", "0", "'QuestionRateLimit:PermitLimit' must be a positive number of questions")]
    [InlineData("QuestionRateLimit:WindowMinutes", "0", "'QuestionRateLimit:WindowMinutes' must be a positive number of minutes")]
    public void Startup_fails_with_a_clear_error_when_a_rate_limit_setting_is_invalid(string key, string? value, string message)
    {
        using var factory = new ApiFactory("Host=localhost;Database=statnice") { Settings = { [key] = value } };

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
    }
}
