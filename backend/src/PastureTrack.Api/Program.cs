using PastureTrack.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddStructuredConsole();
builder.Services.AddApiProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Liveness only: there are no dependencies to check yet.
app.MapHealthChecks("/health");

app.Run();
