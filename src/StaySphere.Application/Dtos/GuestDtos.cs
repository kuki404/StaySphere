using System.ComponentModel.DataAnnotations;
using StaySphere.Application.Common;

namespace StaySphere.Application.Dtos;

/// <summary>Search by name/email/phone, gated by a property the caller must be staffed at — Guest itself is tenant-scoped, not property-scoped, so PropertyId here is purely for the authz check, matching every other list endpoint's shape.</summary>
public record SearchGuestsQuery([Required] Guid PropertyId, string? Search = null, int Page = 1, int PageSize = 20)
{
    public PagedRequest ToPagedRequest() => new(Page, PageSize);
}

public record GuestSummaryDto(Guid Id, string FullName, string Email, string? Phone, int ReservationCount);

public record GuestProfileDto(
    Guid Id, string FirstName, string LastName, string Email, string? Phone, string? Notes,
    bool IsAnonymized, IReadOnlyList<ReservationSummaryDto> Reservations);

public record UpdateGuestRequest(
    [Required] Guid PropertyId, [StringLength(50)] string? Phone, [StringLength(2000)] string? Notes);
