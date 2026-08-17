namespace StaySphere.Domain.Entities;

/// <summary>Which physical Room a Reservation actually occupies — assigned late, at check-in.</summary>
public class RoomAssignment
{
    public Guid Id { get; private set; }
    public Guid ReservationId { get; private set; }
    public Guid RoomId { get; private set; }
    public DateTime AssignedAtUtc { get; private set; }

    private RoomAssignment()
    {
        // EF Core materialization constructor.
    }

    public static RoomAssignment Create(Guid reservationId, Guid roomId) => new()
    {
        Id = Guid.NewGuid(),
        ReservationId = reservationId,
        RoomId = roomId,
        AssignedAtUtc = DateTime.UtcNow
    };
}
