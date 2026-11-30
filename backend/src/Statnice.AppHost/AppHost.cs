// Local development orchestration (ADR-0004). Production uses deploy/docker-compose.yml.
var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL with pgvector. Keep the image in sync with Statnice.Api.Tests (PostgresFixture).
var postgres = builder.AddPostgres("postgres")
    .WithImage("pgvector/pgvector", "0.8.7-pg17")
    .WithDataVolume("statnice-postgres-data");
var database = postgres.AddDatabase("statnice");

// Word → PDF conversion (LibreOffice behind an HTTP API). Only the API calls it; it has no external
// endpoint. Keep the image in sync with Statnice.Api.Tests (GotenbergFixture).
var gotenberg = builder.AddContainer("gotenberg", "gotenberg/gotenberg", "9.10.3")
    .WithHttpEndpoint(targetPort: 3000, name: "http")
    .WithHttpHealthCheck("/health");

// The single admin account (F7), created by the API at first start. Set the password once with
// `dotnet user-secrets set Parameters:admin-password "<at least 12 characters>" --project backend/src/Statnice.AppHost`
// (the Aspire dashboard asks for it otherwise).
var adminUserName = builder.AddParameter("admin-username", "admin");
var adminPassword = builder.AddParameter("admin-password", secret: true);

// OpenRouter (ADR-0001), used for embeddings and answers. Set the key once with
// `dotnet user-secrets set Parameters:openrouter-api-key "<key>" --project backend/src/Statnice.AppHost`.
var openRouterApiKey = builder.AddParameter("openrouter-api-key", secret: true);

// Signs the CAPTCHA's proof-of-work challenges (L2). Generated once and kept in the AppHost's user secrets,
// so nothing needs setting up locally.
var captchaHmacKey = builder.AddParameter(
    "captcha-hmac-key", new GenerateParameterDefault { MinLength = 48, Special = false }, secret: true, persist: true);

// Uploaded files are kept outside the repository, in the AppHost user's local application data.
var storagePath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "statnice", "storage");

var api = builder.AddDotnetProject("api", "../Statnice.Api/Statnice.Api.csproj")
    .WithReference(database)
    .WithEnvironment("Admin__UserName", adminUserName)
    .WithEnvironment("Admin__Password", adminPassword)
    .WithEnvironment("OpenRouter__ApiKey", openRouterApiKey)
    .WithEnvironment("Captcha__HmacKey", captchaHmacKey)
    // Easy challenges locally and in the Playwright runs, which use this stack; production keeps the default.
    .WithEnvironment("Captcha__MaxNumber", "10000")
    .WithEnvironment("Storage__Path", storagePath)
    .WithEnvironment("Gotenberg__BaseUrl", gotenberg.GetEndpoint("http"))
    .WaitFor(database)
    .WaitFor(gotenberg)
    .WithHttpHealthCheck("/health");

// The Vite dev server proxies /api to the backend, so the browser sees one origin like in production.
builder.AddViteApp("frontend", "../../../frontend")
    .WithReference(api)
    .WaitFor(api)
    .WithEndpoint("http", endpoint => endpoint.Port = 5173)
    .WithExternalHttpEndpoints();

builder.Build().Run();
