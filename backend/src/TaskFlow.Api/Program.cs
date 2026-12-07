using System.Globalization;
using System.Text.Json.Serialization;
using Serilog;
using TaskFlow.Api.BackgroundJobs;
using TaskFlow.Api.ErrorHandling;
using TaskFlow.Api.Extensions;
using TaskFlow.Api.Middleware;
using TaskFlow.Api.Realtime;
using TaskFlow.Api.Services;
using TaskFlow.Application;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Infrastructure;
using TaskFlow.Infrastructure.Persistence.Seed;

// Minimal console logger for failures that happen before the host (and Serilog proper) is built.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Don't advertise the server stack.
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

    builder.AddSerilogLogging();
    builder.AddTelemetry();

    builder.Services
        .AddApplication()
        .AddInfrastructure();

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

    builder.Services
        .AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    builder.Services
        .AddApiProblemDetails()
        .AddApiVersioningWithExplorer()
        .AddJwtAuthentication()
        .AddSwaggerWithJwt()
        .AddFrontendCors(builder.Configuration)
        .AddAuthRateLimiting(builder.Configuration)
        .AddTaskFlowHealthChecks()
        .AddRealtime()
        .AddBackgroundJobs();

    var app = builder.Build();

    // Order matters: correlation first so every later log line (including errors) carries the id.
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<SecurityHeadersMiddleware>();
    app.UseStructuredRequestLogging();
    app.UseExceptionHandler();
    app.UseStatusCodePages();

    if (!app.Environment.IsDevelopment())
    {
        // TLS terminates at the ingress or reverse proxy; browsers still receive the HSTS policy.
        app.UseHsts();
    }

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(o => o.DocumentTitle = "TaskFlow API");

        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
    }

    app.UseCors(ServiceCollectionExtensions.FrontendCorsPolicy);
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapTaskFlowHealthChecks();
    app.MapHub<BoardHub>(BoardHub.Path);

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // HostAbortedException is thrown on purpose by design-time tooling (dotnet ef); don't report it as a crash.
    Log.Fatal(ex, "TaskFlow API terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Exposed for WebApplicationFactory-based integration tests.
public partial class Program;
