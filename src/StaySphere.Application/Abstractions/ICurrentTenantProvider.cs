namespace StaySphere.Application.Abstractions;

/// <summary>
/// Resolves the current tenant for the EF Core global query filter to compare against. The
/// implementation (Infrastructure/Multitenancy/CurrentTenantProvider) deliberately reads ONLY the
/// `tenant_id` claim on the validated JWT — never a header, query string, or route value, which
/// would be attacker-controlled input. Null means "no authenticated tenant", which the query
/// filter treats as "match nothing", not "match everything". See docs/adr/0002.
/// </summary>
public interface ICurrentTenantProvider
{
    Guid? TenantId { get; }
}
