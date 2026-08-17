using System.Data.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Respawn;
using StaySphere.Infrastructure.Persistence;
using Testcontainers.MsSql;

namespace StaySphere.IntegrationTests;

/// <summary>
/// One real SQL Server 2025 container for the whole test run (Testcontainers.MsSql), Respawn to
/// reset state between tests instead of a container per test — per dotnet-testing. Program.cs
/// (top-level statements) builds the connection string from Sql:* config before
/// WebApplicationFactory's ConfigureWebHost customization is applied, so that hook arrives too
/// late here — config is set as process env vars in InitializeAsync, before the warm-up
/// CreateClient() call that triggers host build, the same technique BookIt/TaskFlow/ShopSphere use
/// for a static SQL Server instance, adapted for Testcontainers' dynamically assigned port.
/// </summary>
public class StaySphereWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string SaPassword = "IntegrationTests123!";

    private readonly MsSqlContainer sqlContainer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest")
        .WithPassword(SaPassword)
        .Build();

    private DbConnection connection = null!;
    private Respawner respawner = null!;

    public async ValueTask InitializeAsync()
    {
        await sqlContainer.StartAsync();

        Environment.SetEnvironmentVariable("Sql__Host", sqlContainer.Hostname);
        Environment.SetEnvironmentVariable("Sql__Port", sqlContainer.GetMappedPublicPort(1433).ToString());
        Environment.SetEnvironmentVariable("Sql__Password", SaPassword);
        Environment.SetEnvironmentVariable("Sql__Database", "StaySphere_IntegrationTests");
        Environment.SetEnvironmentVariable("Jwt__Secret", "integration-tests-signing-key-at-least-32-characters-long");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "StaySphere.Api");
        Environment.SetEnvironmentVariable("Jwt__Audience", "StaySphere.Client");
        Environment.SetEnvironmentVariable("Cors__AllowedOrigins__0", "http://localhost:5235");

        // Explicitly blank, overriding appsettings.json's local-dev default: AddCachingExtensions
        // only registers the Redis L2 when this is non-empty, and the test environment has no
        // Redis container. Without this override, every write path that invalidates the cache
        // (e.g. ReservationService.CreateAsync) throws RedisConnectionException and the request
        // fails with a 500 — a real bug this exact override caught the first time these tests ran.
        Environment.SetEnvironmentVariable("Redis__ConnectionString", "");

        // High enough that a test exercising "5 failed attempts -> lockout" isn't itself rate
        // limited before it gets there — BookIt/TaskFlow/ShopSphere's pattern.
        Environment.SetEnvironmentVariable("RateLimiting__Auth__PermitLimit", "1000");
        Environment.SetEnvironmentVariable("RateLimiting__Payments__PermitLimit", "1000");
        Environment.SetEnvironmentVariable("RateLimiting__Global__PermitLimit", "10000");

        // Triggers host build (lazy on first Server/CreateClient access). Migration is applied
        // explicitly right after, rather than relying on Program.cs's Development-only seed gate —
        // that keeps the test database's schema deterministic regardless of what
        // ASPNETCORE_ENVIRONMENT the test host happens to run under.
        using (var warmUpClient = CreateClient())
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            await db.Database.MigrateAsync();
        }

        var sqlConnection = new SqlConnection(BuildAdoConnectionString());
        await sqlConnection.OpenAsync();

        respawner = await Respawner.CreateAsync(sqlConnection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            SchemasToInclude = ["dbo"],
            TablesToIgnore = ["__EFMigrationsHistory"]
        });

        connection = sqlConnection;
    }

    public Task ResetDatabaseAsync() => respawner.ResetAsync(connection);

    private string BuildAdoConnectionString() =>
        $"Server={sqlContainer.Hostname},{sqlContainer.GetMappedPublicPort(1433)};" +
        "Database=StaySphere_IntegrationTests;User Id=sa;Password=" + SaPassword +
        ";TrustServerCertificate=True;Encrypt=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseEnvironment("Development");

    public override async ValueTask DisposeAsync()
    {
        await connection.DisposeAsync();
        await sqlContainer.DisposeAsync();
        await base.DisposeAsync();
    }
}

[CollectionDefinition("Integration")]
public class IntegrationCollection : ICollectionFixture<StaySphereWebApplicationFactory>;
