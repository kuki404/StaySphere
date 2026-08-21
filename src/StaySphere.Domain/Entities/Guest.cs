using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

/// <summary>
/// A hotel guest — deliberately separate from ApplicationUser (Infrastructure/Identity): most
/// guests never get a login, and guest PII (see GDPR erasure below) has a different lifecycle from
/// an authenticated account.
/// </summary>
public class Guest : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>Set by Anonymize() for GDPR erasure — the financial trail (Payments, Folios) survives, the person's identity doesn't.</summary>
    public bool IsAnonymized { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private Guest()
    {
        // EF Core materialization constructor.
    }

    public static Guest Create(Guid tenantId, string firstName, string lastName, string email, string? phone = null)
    {
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
        {
            throw new ArgumentException("Guest first and last name are required.");
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("Guest email is required.", nameof(email));
        }

        return new Guest
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            Phone = phone,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>Front-desk-editable contact fields. Phone/Notes have no format validation here — the plan treats them as free text captured by whoever's on the desk.</summary>
    public void UpdateContactInfo(string? phone, string? notes)
    {
        if (IsAnonymized)
        {
            throw new Exceptions.DomainException("Cannot edit an anonymized guest.");
        }

        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    /// <summary>
    /// GDPR erasure: replaces identifying fields with placeholders and flags the record, but does
    /// NOT delete the Guest row or anything it's referenced by — Reservation/Folio/Payment rows
    /// keep pointing at a real (now-anonymized) guest, because the financial record must be
    /// retained regardless of an erasure request. See docs/adr entries in the plan for the
    /// reasoning; enforced here so no caller can accidentally hard-delete a guest with a payment
    /// history instead.
    /// </summary>
    public void Anonymize()
    {
        if (IsAnonymized)
        {
            return;
        }

        FirstName = "Redacted";
        LastName = "Guest";
        Email = $"redacted-{Id:N}@anonymized.local";
        Phone = null;
        Notes = null;
        IsAnonymized = true;
    }
}
