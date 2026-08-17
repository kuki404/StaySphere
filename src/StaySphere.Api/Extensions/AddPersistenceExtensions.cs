using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Abstractions;
using StaySphere.Infrastructure.Interceptors;
using StaySphere.Infrastructure.Multitenancy;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Extensions;

public static class AddPersistenceExtensions
{
    /// <summary>
    /// Plain AddDbContext, not AddDbContextPool: StaySphereDbContext takes a scoped
    /// ICurrentTenantProvider resolved per-request from the JWT claim, and pooling a context whose
    /// constructor depends on a scoped, request-derived service fails DI callsite validation at
    /// startup — the same trade-off TaskFlow's Program.cs documents.
    /// </summary>
    public static WebApplicationBuilder AddPersistence(this WebApplicationBuilder builder)
    {
        var connectionString = SqlConnectionStringFactory.Build(builder.Configuration);

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentTenantProvider, CurrentTenantProvider>();
        builder.Services.AddSingleton<AuditableSaveChangesInterceptor>();

        builder.Services.AddDbContext<StaySphereDbContext>((sp, options) =>
            options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
                .EnableSensitiveDataLogging(builder.Environment.IsDevelopment())
                .AddInterceptors(sp.GetRequiredService<AuditableSaveChangesInterceptor>()));

        return builder;
    }
}
