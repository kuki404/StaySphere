using Microsoft.Extensions.Configuration;

namespace StaySphere.Infrastructure.Persistence;

/// <summary>
/// Composes the SQL Server connection string from discrete Sql:Host/Port/Database/Password
/// config keys instead of a single ConnectionStrings entry, so User Secrets (local dev), env vars
/// (docker compose), and CI all flow through one path and the password never needs to appear in a
/// checked-in ConnectionStrings value.
/// </summary>
public static class SqlConnectionStringFactory
{
    public static string Build(IConfiguration configuration)
    {
        var host = configuration["Sql:Host"] ?? "localhost";
        var port = configuration["Sql:Port"] ?? "1436";
        var database = configuration["Sql:Database"] ?? "StaySphere";
        var password = configuration["Sql:Password"];

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Sql:Password is not configured. Set it with: " +
                "dotnet user-secrets set \"Sql:Password\" \"<your-local-sa-password>\" " +
                "--project src/StaySphere.Api");
        }

        return $"Server={host},{port};Database={database};User Id=sa;Password={password};" +
               "TrustServerCertificate=True;Encrypt=True";
    }
}
