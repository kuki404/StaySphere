using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using StaySphere.Application.Abstractions;

namespace StaySphere.Infrastructure.Persistence;

/// <summary>
/// Design-time factory used by `dotnet ef migrations add` — never runs inside the app itself.
/// Reads User Secrets from the shared UserSecretsId (see StaySphere.Infrastructure.csproj) so
/// `dotnet ef` picks up the same local Sql:Password the running Api process uses.
/// </summary>
public class StaySphereDbContextFactory : IDesignTimeDbContextFactory<StaySphereDbContext>
{
    public StaySphereDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<StaySphereDbContextFactory>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = SqlConnectionStringFactory.Build(configuration);

        var optionsBuilder = new DbContextOptionsBuilder<StaySphereDbContext>();
        optionsBuilder.UseSqlServer(connectionString);

        return new StaySphereDbContext(optionsBuilder.Options, new DesignTimeTenantProvider());
    }

    /// <summary>No request exists at design time — migrations don't need a real tenant, only a schema.</summary>
    private sealed class DesignTimeTenantProvider : ICurrentTenantProvider
    {
        public Guid? TenantId => null;
    }
}
