using Statnice.Api.Composition;
using Statnice.Api.Endpoints.Admin;
using Statnice.Api.Endpoints.Auth;
using Statnice.Api.Endpoints.Captcha;
using Statnice.Api.Endpoints.Chat;
using Statnice.Api.Endpoints.Documents;
using Statnice.Api.Endpoints.Quiz;
using Statnice.Api.Endpoints.SystemStatus;
using Statnice.Api.Endpoints.Topics;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStatnice();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// First, so everything after it (log-in throttling, logs) sees the real client address.
app.UseForwardedHeaders();
app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();

var api = app.MapGroup("/api");
api.MapSystemStatus();
api.MapAuth();
api.MapDocuments();
api.MapTopics();
api.MapCaptcha();
api.MapChat();
api.MapQuiz();
api.MapAdmin();

app.Run();
