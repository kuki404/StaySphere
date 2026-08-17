namespace StaySphere.Domain.Entities;

/// <summary>A hotel group — the top-level isolation boundary. See docs/adr/0002.</summary>
public class Tenant
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    private Tenant()
    {
        // EF Core materialization constructor.
    }

    public static Tenant Create(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Tenant name is required.", nameof(name));
        }

        return new Tenant
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}
