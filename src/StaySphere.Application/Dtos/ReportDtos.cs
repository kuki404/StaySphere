namespace StaySphere.Application.Dtos;

/// <summary>
/// The three metrics every hotelier actually tracks: Occupancy% (rooms sold / rooms available),
/// ADR (average daily rate — revenue / room-nights sold), RevPAR (revenue per available room —
/// ADR x Occupancy%, or equivalently revenue / room-nights available). Computed from the same
/// RoomTypeInventory ledger and ReservationNight price snapshots the booking flow already writes —
/// no separate reporting table to keep in sync.
/// </summary>
public record OccupancyReportDto(
    DateOnly From, DateOnly To, int RoomNightsAvailable, int RoomNightsSold,
    decimal OccupancyPercent, decimal Adr, decimal RevPar, string Currency);

public record DailyOccupancyRow(DateOnly Date, int Available, int Sold, decimal OccupancyPercent, decimal Revenue);
