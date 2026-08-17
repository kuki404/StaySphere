using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

/// <summary>
/// One night of a Reservation, with the price locked in at booking time. A later RatePlan/RoomType
/// price change must never rewrite this row — ShopSphere's price-snapshot lesson applied here.
/// </summary>
public class ReservationNight
{
    public Guid Id { get; private set; }
    public Guid ReservationId { get; private set; }
    public DateOnly Date { get; private set; }
    public Money PriceSnapshot { get; private set; }

    private ReservationNight()
    {
        // EF Core materialization constructor.
    }

    public static ReservationNight Create(Guid reservationId, DateOnly date, Money priceSnapshot) => new()
    {
        Id = Guid.NewGuid(),
        ReservationId = reservationId,
        Date = date,
        PriceSnapshot = priceSnapshot
    };
}
