namespace StaySphere.Api.Extensions;

public static class AddCorsExtensions
{
    public const string WebClientPolicy = "WebClient";

    /// <summary>Allowlist from configuration in every environment — AllowAnyOrigin + AllowCredentials are mutually exclusive by design, so an explicit origin list is required for the Blazor client's cookie-free bearer calls anyway.</summary>
    public static WebApplicationBuilder AddCorsPolicy(this WebApplicationBuilder builder)
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        builder.Services.AddCors(options =>
        {
            options.AddPolicy(WebClientPolicy, policy =>
                policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials());
        });

        return builder;
    }
}
