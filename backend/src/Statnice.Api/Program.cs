using Statnice.Api.Composition;
using Statnice.Api.Endpoints.SystemStatus;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStatnice();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapDefaultEndpoints();

var api = app.MapGroup("/api");
api.MapSystemStatus();

app.Run();
