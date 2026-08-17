using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

/// <summary>
/// A booked stay. Nights (with locked-in prices) live in <see cref="ReservationNight"/>; the room
/// actually occupied is assigned late, at check-in, via <see cref="RoomAssignment"/> — real hotels
/// don't commit to a specific physical room until then. State transitions are guard-clause methods
/// throwing DomainException, the same shape as BookIt's Booking aggregate.
/// </summary>
public class Reservation : IHasTenant
{
    private const string ReferenceAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O/1/I

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid GuestId { get; private set; }
    public Guid RoomTypeId { get; private set; }
    public Guid RatePlanId { get; private set; }
    public string ConfirmationCode { get; private set; } = string.Empty;
    public DateOnly CheckInDate { get; private set; }
    public DateOnly CheckOutDate { get; private set; }
    public int RoomCount { get; private set; }
    public ReservationStatus Status { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }

    private Reservation()
    {
        // EF Core materialization constructor.
    }

    public static Reservation Create(
        Guid tenantId, Guid propertyId, Guid guestId, Guid roomTypeId, Guid ratePlanId,
        DateOnly checkInDate, DateOnly checkOutDate, int roomCount)
    {
        if (checkInDate >= checkOutDate)
        {
            throw new ArgumentException("Check-in date must be before check-out date.");
        }

        if (roomCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(roomCount), "Room count must be positive.");
        }

        return new Reservation
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            GuestId = guestId,
            RoomTypeId = roomTypeId,
            RatePlanId = ratePlanId,
            ConfirmationCode = GenerateReferenceCode(),
            CheckInDate = checkInDate,
            CheckOutDate = checkOutDate,
            RoomCount = roomCount,
            Status = ReservationStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public int NightCount => CheckOutDate.DayNumber - CheckInDate.DayNumber;

    public void Confirm()
    {
        if (Status != ReservationStatus.Pending)
        {
            throw new DomainException($"Cannot confirm a reservation in '{Status}' status.");
        }

        Status = ReservationStatus.Confirmed;
    }

    public void CheckIn()
    {
        if (Status != ReservationStatus.Confirmed)
        {
            throw new DomainException($"Cannot check in a reservation in '{Status}' status.");
        }

        Status = ReservationStatus.CheckedIn;
    }

    public void CheckOut()
    {
        if (Status != ReservationStatus.CheckedIn)
        {
            throw new DomainException($"Cannot check out a reservation in '{Status}' status.");
        }

        Status = ReservationStatus.CheckedOut;
    }

    public void Cancel()
    {
        if (Status is ReservationStatus.CheckedOut or ReservationStatus.Cancelled or ReservationStatus.NoShow)
        {
            throw new DomainException($"Cannot cancel a reservation in '{Status}' status.");
        }

        Status = ReservationStatus.Cancelled;
    }

    public void MarkNoShow()
    {
        if (Status != ReservationStatus.Confirmed)
        {
            throw new DomainException($"Cannot mark a reservation in '{Status}' status as a no-show.");
        }

        Status = ReservationStatus.NoShow;
    }

    private static string GenerateReferenceCode()
    {
        Span<char> buffer = stackalloc char[6];
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] = ReferenceAlphabet[Random.Shared.Next(ReferenceAlphabet.Length)];
        }

        return $"SS-{new string(buffer)}";
    }
}
