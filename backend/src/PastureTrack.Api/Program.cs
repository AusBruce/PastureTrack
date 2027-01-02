using PastureTrack.Api.Features.Alerts;
using PastureTrack.Api.Features.Assignments;
using PastureTrack.Api.Features.Dashboard;
using PastureTrack.Api.Features.Devices;
using PastureTrack.Api.Features.Livestock;
using PastureTrack.Api.Features.Map;
using PastureTrack.Api.Features.Movements;
using PastureTrack.Api.Features.Paddocks;
using PastureTrack.Api.Features.Settings;
using PastureTrack.Api.Features.Simulator;
using PastureTrack.Api.Features.Telemetry;
using PastureTrack.Api.Infrastructure;
using PastureTrack.Api.Infrastructure.Live;
using PastureTrack.Api.Infrastructure.Monitoring;
using PastureTrack.Api.Infrastructure.Persistence;
using PastureTrack.Api.Infrastructure.Seeding;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddStructuredConsole();
builder.Services.AddApiProblemDetails();
builder.Services.AddExceptionHandler<DatabaseBusyHandler>();
// A body that cannot be read is a 400 everywhere; by default Development throws instead.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseReadyCheck>("database", tags: [DatabaseReadyCheck.Tag]);
builder.Services.AddOpenApi();
builder.Services.AddPersistence();
builder.Services.AddSignalR();
builder.Services.AddSingleton<ILiveNotifier, SignalRLiveNotifier>();
builder.Services.AddAlerts();
builder.Services.AddFarmSettings();
// In every mode: it runs in process, and no request can reach it.
builder.Services.AddSingleton<AlertMonitor>();
builder.Services.AddHostedService(services => services.GetRequiredService<AlertMonitor>());
builder.Services.AddDashboard();
builder.Services.AddLivestock();
builder.Services.AddDevices();
builder.Services.AddAssignments();
builder.Services.AddPaddocks();
builder.Services.AddMonitoringSettings();
builder.Services.AddMap();
builder.Services.AddSimulator();
builder.Services.AddTelemetryRetention();
builder.Services.AddMovements();

var app = builder.Build();

try
{
    WriteAccess.RefuseWritableOutsideDevelopment(app.Environment, app.Configuration);

    if (args is ["seed"])
    {
        return await SeedCommand.RunAsync(app);
    }

    app.UseExceptionHandler();
    app.UseStatusCodePages();
    // Ahead of routing, so that a read-only server refuses a change before anything looks at it.
    app.UseReadOnlyGuard();
    app.UseRouting();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
    }

    // Liveness only: it does not query the database.
    app.MapHealthChecks("/health", new() { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains(DatabaseReadyCheck.Tag) });
    app.MapDashboard();
    app.MapLivestock();
    app.MapDevices();
    app.MapAssignments();
    app.MapPaddocks();
    app.MapFarmMap();
    app.MapSimulator();
    app.MapMovements();
    app.MapCapabilities();
    app.MapAlerts();
    app.MapFarmSettings();
    app.MapHub<MonitoringHub>(MonitoringHub.Path);
    app.MapWebApplication();

    app.LogStart();

    // Locally, pending migrations are applied at start-up, and seeding is a separate command. A
    // demonstration deployment asks for both: the schema brought up to date and, only if the database
    // holds nothing, the simulated farm. Neither ever deletes or replaces data.
    var initialiseDemo = app.Configuration.GetValue<bool>("Database:InitialiseDemo");
    if (app.Environment.IsDevelopment() || initialiseDemo)
    {
        await app.MigrateDatabaseAsync();
    }

    if (initialiseDemo)
    {
        await app.SeedIfEmptyAsync();
    }

    await app.RunAsync();
    return 0;
}
// As a container's first process, an unhandled exception would not end it: Linux ignores the
// signal .NET raises for process 1, and a server that refused to start would stay up, serving nothing.
catch (Exception exception) when (Environment.ProcessId == 1)
{
    StartupLog.LogFailure(app.Logger, exception);
    await app.DisposeAsync(); // flushes the log
    return 1;
}
