using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

/// <summary>One physical hotel inside a Tenant (hotel group).</summary>
public class Property : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string TimeZoneId { get; private set; } = "UTC";
    public string Currency { get; private set; } = "EUR";

    /// <summary>Local hour (0-23) at which the night audit rolls the business date forward.</summary>
    public int BusinessDateRolloverHour { get; private set; }

    /// <summary>
    /// The property's current operating date for folio/audit purposes — distinct from the
    /// calendar date because a hotel's "today" doesn't change at midnight, it changes when the
    /// night audit runs (see NightAuditService).
    /// </summary>
    public DateOnly CurrentBusinessDate { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private Property()
    {
        // EF Core materialization constructor.
    }

    public static Property Create(
        Guid tenantId, string name, string timeZoneId, string currency, DateOnly openingBusinessDate,
        int businessDateRolloverHour = 3)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Property name is required.", nameof(name));
        }

        if (businessDateRolloverHour is < 0 or > 23)
        {
            throw new ArgumentOutOfRangeException(nameof(businessDateRolloverHour), "Rollover hour must be 0-23.");
        }

        return new Property
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = name.Trim(),
            TimeZoneId = timeZoneId,
            Currency = currency.ToUpperInvariant(),
            BusinessDateRolloverHour = businessDateRolloverHour,
            CurrentBusinessDate = openingBusinessDate,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    /// <summary>Advances the business date by exactly one day. Called once per run by the night audit.</summary>
    public void AdvanceBusinessDate() => CurrentBusinessDate = CurrentBusinessDate.AddDays(1);
}
