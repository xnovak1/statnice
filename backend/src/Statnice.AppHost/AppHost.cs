// Local development orchestration (ADR-0004). Production uses deploy/docker-compose.yml.
var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL with pgvector. Keep the image in sync with Statnice.Api.Tests (PostgresFixture).
var postgres = builder.AddPostgres("postgres")
    .WithImage("pgvector/pgvector", "0.8.7-pg17")
    .WithDataVolume("statnice-postgres-data");
var database = postgres.AddDatabase("statnice");

// Word → PDF conversion (LibreOffice behind an HTTP API); used from the Word upload ticket on.
builder.AddContainer("gotenberg", "gotenberg/gotenberg", "9.10.3")
    .WithHttpEndpoint(targetPort: 3000, name: "http");

var api = builder.AddDotnetProject("api", "../Statnice.Api/Statnice.Api.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

// The Vite dev server proxies /api to the backend, so the browser sees one origin like in production.
builder.AddViteApp("frontend", "../../../frontend")
    .WithReference(api)
    .WaitFor(api)
    .WithEndpoint("http", endpoint => endpoint.Port = 5173)
    .WithExternalHttpEndpoints();

builder.Build().Run();
