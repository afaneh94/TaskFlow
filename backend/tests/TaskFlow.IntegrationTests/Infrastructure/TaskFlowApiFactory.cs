using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Respawn;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API in-memory (TestServer) against a real SQL Server database.
/// <list type="bullet">
/// <item>Server: <c>TEST_SQL_CONNECTION</c> (CI points it at a SQL Server service container), else LocalDB.</item>
/// <item>Each run creates a uniquely named database, applies the EF migrations (so migrations are tested too) and
/// drops it at the end.</item>
/// <item>Respawn wipes all data between tests while keeping the schema, which is far cheaper than re-migrating.</item>
/// </list>
/// </summary>
public sealed class TaskFlowApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SigningKey = "integration-tests-signing-key-not-a-secret-0123456789";
    private const string DefaultServer = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=True";

    private Respawner? _respawner;

    public TaskFlowApiFactory()
    {
        var builder = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("TEST_SQL_CONNECTION") is { Length: > 0 } fromEnv ? fromEnv : DefaultServer)
        {
            InitialCatalog = $"TaskFlow_IT_{Guid.NewGuid():N}"
        };
        ConnectionString = builder.ConnectionString;
    }

    public string ConnectionString { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        // Tests drive the reminder logic explicitly; a timer firing mid-test would make them flaky.
        builder.UseSetting("Jobs:DueDateNotifications:Enabled", "false");
        builder.UseSetting("RateLimiting:Auth:PermitLimit", "10000");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
    }

    /// <summary>
    /// Cookies are only sent back over HTTPS because the refresh cookie is Secure; TestServer ignores the scheme.
    /// </summary>
    public HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false
    });

    public async Task InitializeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = ["__EFMigrationsHistory"]
        });
    }

    public async Task ResetDatabaseAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
    }

    public async Task<T> WithDbContextAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }

        await DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<TaskFlowApiFactory>
{
    public const string Name = "TaskFlow API";
}

/// <summary>Base class: every test starts from an empty (but migrated) database.</summary>
[Collection(ApiTestGroup.Name)]
public abstract class ApiTestBase(TaskFlowApiFactory factory) : IAsyncLifetime
{
    protected TaskFlowApiFactory Factory { get; } = factory;

    public Task InitializeAsync() => Factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    protected HttpClient NewClient() => Factory.CreateApiClient();

    /// <summary>Registers a fresh user and returns a client that sends their bearer token (and holds their cookie).</summary>
    protected async Task<TestUser> RegisterAsync(string name)
    {
        var client = NewClient();
        var email = $"{name.ToLowerInvariant()}@it.test";
        var response = await client.PostJsonAsync("/api/v1/auth/register", new { email, displayName = name, password = "Passw0rd!" });
        response.EnsureSuccessStatusCode();
        var auth = await response.ReadAsync<AuthBody>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        return new TestUser(auth.User.Id, email, name, auth.AccessToken, client);
    }
}

public sealed record TestUser(int Id, string Email, string Name, string AccessToken, HttpClient Client);

public sealed record AuthBody(string AccessToken, DateTime ExpiresAtUtc, UserBody User);

public sealed record UserBody(int Id, string Email, string DisplayName);
